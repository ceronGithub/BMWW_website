# clo1a_sync.ps1  (launched by clo1a_sync.bat)
# Purpose: keep reading the paths set in CLO1A.exe (CLO1A_settings.json) and send every new or changed file to the Server path.
#   PTR, FS   : the path is the folder that holds the year folders. The newest Year\Month folder is picked
#               automatically (by date modified, so typos in the folder names do not matter).
#   PROFILE   : that folder only (no subfolders).
#   MASTER    : that folder only (no subfolders).
#   CLO1A     : that folder and all its subfolders (the subfolders are kept on the server).
#   A blank path is skipped. Sources are only read: this script never changes or deletes them.
# A path can be a folder (all its files) or a single file.
# Scan: every 2 seconds (fixed).
# Saving path (set by the user in CLO1A.exe): settings, sent state, sync.log and heartbeat.txt are saved and updated there (default %APPDATA%\CLO1A).
# Machine name (asked in CLO1A.exe, required): all sent files are inside that subfolder.
# Sent files go to   <Server>\CLO1A\<MachineName>\<KIND>\<yyyy-MM-dd>\...   (date = the file's date modified; subfolders of the CLO1A path are kept under the date)
# What was sent (with Machine and Sender PC) is logged in   <Server>\CLO1A\_log\<PC>.csv   (the Dashboard CLO1A tab reads it).
# Each cycle also writes   <Server>\CLO1A\_status\<PC>.txt   so the Dashboard can show the sender is alive.
# First run for a path: files already there are remembered (not sent); only the newest file is sent.
# SRV-02: also copies (one direction, Saving path -> Server) the settings and sync.log to   <Server>\CLO1A\_saving\<PC>\settings\*   and   <Server>\CLO1A\_saving\<PC>\sync.log
#   (status.txt is copied by clo1a_status_detector.ps1). Temporary .part name first, then rename; only new or changed files; nothing is deleted on the Server.
param([int]$DefaultInterval = 2)

$ErrorActionPreference = 'SilentlyContinue'
$pc           = $env:COMPUTERNAME

# Saving path: where CLO1A keeps ALL its files (settings\CLO1A_settings.json, sent_state.txt, sync.log, heartbeat.txt).
# The user sets it in CLO1A.exe. Only the small pointer file saving_path.txt always stays in %APPDATA%\CLO1A.
# Blank / missing / not usable = the default folder %APPDATA%\CLO1A. It is checked again every cycle, so a change is followed without a restart.
$defaultDir = Join-Path $env:APPDATA 'CLO1A'
New-Item -ItemType Directory -Force -Path $defaultDir | Out-Null
$locator = Join-Path $defaultDir 'saving_path.txt'

function Get-SavingDir {
    $dir = $defaultDir
    try {
        if (Test-Path -LiteralPath $locator) {
            $line = (Get-Content -LiteralPath $locator -Encoding UTF8 | Where-Object { $_.Trim() -ne '' } | Select-Object -First 1)
            if ($line) {
                $cand = $line.Trim().Trim('"')
                New-Item -ItemType Directory -Force -Path $cand -ErrorAction Stop | Out-Null
                if (Test-Path -LiteralPath $cand) { $dir = $cand }
            }
        }
    } catch { $dir = $defaultDir }
    return $dir
}

function Set-Paths {
    $script:appData      = Get-SavingDir
    # settings are in the 'settings' subfolder of the Saving path
    $script:settingsFile = Join-Path (Join-Path $script:appData 'settings') 'CLO1A_settings.json'
    # old place (before the settings subfolder existed): use it only until CLO1A.exe saves the settings into the subfolder
    $legacySettings = Join-Path $script:appData 'CLO1A_settings.json'
    if (-not (Test-Path -LiteralPath $script:settingsFile) -and (Test-Path -LiteralPath $legacySettings)) { $script:settingsFile = $legacySettings }
    $script:stateFile    = Join-Path $script:appData 'sent_state.txt'
    $script:logFile      = Join-Path $script:appData 'sync.log'
    $script:beatFile     = Join-Path $script:appData 'heartbeat.txt'
}
Set-Paths

# only one sync at a time
$mutex = New-Object System.Threading.Mutex($false, 'Local\CLO1A.Sync')
if (-not $mutex.WaitOne(0)) { exit 0 }

function Write-Log([string]$text) {
    Add-Content -LiteralPath $logFile -Value ("{0}  {1}" -f (Get-Date -Format 'yyyy-MM-dd hh:mm:ss tt'), $text)
    if ((Get-Item -LiteralPath $logFile).Length -gt 500KB) { Set-Content -LiteralPath $logFile -Value '' }
}

$lastWarn = @{}
function Warn-Once([string]$key, [string]$text) {
    $now = Get-Date
    if (-not $lastWarn.ContainsKey($key) -or ($now - $lastWarn[$key]).TotalMinutes -gt 10) {
        $lastWarn[$key] = $now
        Write-Log $text
    }
}

# ---------- SRV-02: copy of the Saving path files on the Server (Saving path -> Server only; the Saving path is never changed) ----------
# <Server>\CLO1A\_saving\<PC>\<rel>   Copy to a temporary .part name first, then rename. Only new or changed files (size + date modified).
# Nothing is deleted on the Server. A failure is logged (once per 10 minutes per file) and tried again on the next round.
$lastMirror = [datetime]::MinValue
function Copy-ToServerSaving([string]$src, [string]$serverRoot, [string]$rel) {
    $dest = Join-Path (Join-Path (Join-Path $serverRoot '_saving') $pc) $rel
    $tmp = $null
    try {
        $si = Get-Item -LiteralPath $src -ErrorAction Stop
        if (Test-Path -LiteralPath $dest) {
            $di = Get-Item -LiteralPath $dest -ErrorAction Stop
            if ($di.Length -eq $si.Length -and [math]::Abs(($di.LastWriteTimeUtc - $si.LastWriteTimeUtc).TotalSeconds) -le 2) { return $false }
        }
        New-Item -ItemType Directory -Force -Path (Split-Path -Parent $dest) -ErrorAction Stop | Out-Null
        $tmp = $dest + '.' + [guid]::NewGuid().ToString('N').Substring(0, 6) + '.part'
        $in = New-Object System.IO.FileStream($src, [System.IO.FileMode]::Open, [System.IO.FileAccess]::Read, [System.IO.FileShare]::ReadWrite)
        try {
            $out = New-Object System.IO.FileStream($tmp, [System.IO.FileMode]::CreateNew, [System.IO.FileAccess]::Write, [System.IO.FileShare]::None)
            try { $in.CopyTo($out) } finally { $out.Close() }
        } finally { $in.Close() }
        (Get-Item -LiteralPath $tmp -ErrorAction Stop).LastWriteTimeUtc = $si.LastWriteTimeUtc
        Move-Item -LiteralPath $tmp -Destination $dest -Force -ErrorAction Stop
        $tmp = $null
        return $true
    } catch {
        Warn-Once ('mirror:' + $rel) ('Could not copy ' + $rel + ' to the server Saving folder: ' + $_.Exception.Message)
        return $false
    } finally {
        if ($tmp) { try { if ([System.IO.File]::Exists($tmp)) { [System.IO.File]::Delete($tmp) } } catch { } }
    }
}

# Key = key in CLO1A_settings.json. YearMonth = go down into the newest Year\Month folder. Recurse = include subfolders.
$Kinds = @(
    @{ Name = 'PTR';     Key = 'PtrPath';     YearMonth = $true;  Recurse = $false },
    @{ Name = 'FS';      Key = 'FsPath';      YearMonth = $true;  Recurse = $false },
    @{ Name = 'PROFILE'; Key = 'ProfilePath'; YearMonth = $false; Recurse = $false },
    @{ Name = 'MASTER';  Key = 'MasterPath';  YearMonth = $false; Recurse = $false },
    @{ Name = 'CLO1A';   Key = 'Clo1aPath';   YearMonth = $false; Recurse = $true  }
)

# ---------- what was already sent (kind|full path -> size|ticks), and "first run done" markers (#kind|path) ----------
$state = @{}
function Load-State {
    $script:state = @{}
    if (Test-Path -LiteralPath $stateFile) {
        foreach ($line in (Get-Content -LiteralPath $stateFile -Encoding UTF8)) {
            if ([string]::IsNullOrEmpty($line)) { continue }
            if ($line.StartsWith('#')) { $script:state[$line] = '1'; continue }
            $p = $line -split "`t"
            if ($p.Count -ge 3) { $script:state[$p[0]] = $p[1] + '|' + $p[2] }
        }
    }
}
Load-State

function Save-State {
    $out = New-Object System.Collections.Generic.List[string]
    foreach ($k in $state.Keys) {
        if ($k.StartsWith('#')) { $out.Add($k) }
        else {
            $v = $state[$k].Split('|')
            $out.Add($k + "`t" + $v[0] + "`t" + $v[1])
        }
    }
    Set-Content -LiteralPath $stateFile -Value $out -Encoding UTF8
}

function Csv([string]$s) { return '"' + ($s -replace '"', '""') + '"' }

# PTR / FS: go down into the newest subfolder (year), then the newest again (month). No subfolder = stay.
function Resolve-Folder([string]$base, [bool]$yearMonth) {
    if (-not $yearMonth) { return $base }
    $cur = $base
    for ($i = 0; $i -lt 2; $i++) {
        $sub = @(Get-ChildItem -LiteralPath $cur -Directory | Sort-Object LastWriteTime -Descending)
        if ($sub.Count -eq 0) { break }
        $cur = $sub[0].FullName
    }
    return $cur
}

# Machine: AP07 style code from the file name (e.g. 12061AP07M1); for .DAT files also from the header (Machine#:CLO1AP07).
function Get-Machine([System.IO.FileInfo]$f) {
    $rx = '(?i)(?<![A-Z])AP\d{2}(?!\d)'
    $m = [regex]::Match($f.Name, $rx)
    if ($m.Success) { return $m.Value.ToUpper() }
    if ($f.Extension -ieq '.dat') {
        try {
            $fs = New-Object System.IO.FileStream($f.FullName, [System.IO.FileMode]::Open, [System.IO.FileAccess]::Read, [System.IO.FileShare]::ReadWrite)
            try {
                $buf = New-Object byte[] 400
                $n = $fs.Read($buf, 0, 400)
                $head = [System.Text.Encoding]::ASCII.GetString($buf, 0, $n)
            } finally { $fs.Close() }
            $h = [regex]::Match($head, 'Machine#:([A-Za-z0-9_\-]+)')
            if ($h.Success) {
                $a = [regex]::Match($h.Groups[1].Value, $rx)
                if ($a.Success) { return $a.Value.ToUpper() }
                return $h.Groups[1].Value
            }
        } catch { }
    }
    return ''
}

# Lot DAT (header "Start Wafer#:"): the machine updates it every lap, so it is sent while it is still being written.
$isLot = @{}
$lotSentAt = @{}
function Test-LotDat([System.IO.FileInfo]$f) {
    if ($f.Extension -ine '.dat') { return $false }
    if ($isLot.ContainsKey($f.FullName)) { return $isLot[$f.FullName] }
    $fs = $null
    try {
        $fs = New-Object System.IO.FileStream($f.FullName, 'Open', 'Read', 'ReadWrite')
        $buf = New-Object byte[] 40
        $n = $fs.Read($buf, 0, 40)
        if ($n -lt 13) { return $false }
        $isLot[$f.FullName] = [System.Text.Encoding]::ASCII.GetString($buf, 0, $n).StartsWith('Start Wafer#:')
        return $isLot[$f.FullName]
    } catch { return $false } finally { if ($fs) { $fs.Close() } }
}

# real size from an open handle: the folder listing can be old while the machine still holds the file
function Get-LiveLength([string]$path) {
    try {
        $fs = New-Object System.IO.FileStream($path, 'Open', 'Read', 'ReadWrite')
        try { return $fs.Length } finally { $fs.Close() }
    } catch { return -1 }
}

# $rel passed in is already <yyyy-MM-dd>\<name or subfolder\name>
# copy to a temporary name first, then rename, so the server never shows a half-copied file
function Send-One([string]$machine, [string]$kind, [System.IO.FileInfo]$f, [string]$rel, [string]$serverRoot) {
    $dest = Join-Path (Join-Path (Join-Path $serverRoot $machine) $kind) $rel
    $tmp  = $dest + '.clo1a_tmp'
    try {
        New-Item -ItemType Directory -Force -Path (Split-Path -Parent $dest) -ErrorAction Stop | Out-Null
        $in = New-Object System.IO.FileStream($f.FullName, [System.IO.FileMode]::Open, [System.IO.FileAccess]::Read, [System.IO.FileShare]::ReadWrite)
        try {
            $out = New-Object System.IO.FileStream($tmp, [System.IO.FileMode]::Create, [System.IO.FileAccess]::Write, [System.IO.FileShare]::None)
            try { $in.CopyTo($out) } finally { $out.Close() }
        } finally { $in.Close() }
        if ([System.IO.File]::Exists($dest)) { [System.IO.File]::Delete($dest) }
        [System.IO.File]::Move($tmp, $dest)
        return $true
    } catch {
        Write-Log ("Send failed ({0}): {1}" -f $f.FullName, $_.Exception.Message)
        try { if ([System.IO.File]::Exists($tmp)) { [System.IO.File]::Delete($tmp) } } catch { }
        return $false
    }
}

$header = 'SentTime,SenderPC,Machine,Kind,FileName,RelativePath,SizeKB,SourcePath'
function Add-Manifest([string]$kind, [string]$machine, [System.IO.FileInfo]$f, [string]$rel, [string]$serverRoot) {
    try {
        $dir = Join-Path $serverRoot '_log'
        New-Item -ItemType Directory -Force -Path $dir | Out-Null
        $file = Join-Path $dir ($pc + '.csv')
        if (Test-Path -LiteralPath $file) {
            if ((Get-Item -LiteralPath $file).Length -gt 5MB) {
                Move-Item -LiteralPath $file -Destination ($file + '.old' + (Get-Date -Format 'yyyyMMddHHmmss')) -Force
                Set-Content -LiteralPath $file -Value $header -Encoding UTF8
            }
        } else {
            Set-Content -LiteralPath $file -Value $header -Encoding UTF8
        }
        $cols = @((Get-Date -Format 'yyyy-MM-dd HH:mm:ss'), $pc, $machine, $kind, $f.Name, $rel, [string][math]::Ceiling($f.Length / 1KB), $f.FullName)
        Add-Content -LiteralPath $file -Value (($cols | ForEach-Object { Csv ([string]$_) }) -join ',') -Encoding UTF8
    } catch {
        Write-Log ("Could not write the send log: " + $_.Exception.Message)
    }
}

Write-Log "Started. Checking every $DefaultInterval seconds. Saving path: $appData"
$cfg = $null
while ($true) {
    # follow the Saving path if the user changed it in CLO1A.exe (the files were copied there by CLO1A.exe)
    $prevDir = $appData
    Set-Paths
    if ($appData -ne $prevDir) {
        Write-Log ("Saving path changed: " + $prevDir + " -> " + $appData)
        if (Test-Path -LiteralPath $stateFile) { Load-State } else { Save-State }
    }
    # keep the last good settings if the file cannot be read for a moment (for example a network Saving path that is briefly down)
    if (Test-Path -LiteralPath $settingsFile) {
        try {
            $newCfg = Get-Content -LiteralPath $settingsFile -Raw -Encoding UTF8 | ConvertFrom-Json
            if ($newCfg) { $cfg = $newCfg }
        } catch { }
    }
    $interval = $DefaultInterval
    Set-Content -LiteralPath $beatFile -Value (Get-Date -Format 'yyyy-MM-dd HH:mm:ss')

    $server = ''
    if ($cfg -and $cfg.ServerPath) { $server = ([string]$cfg.ServerPath).Trim() }
    $machineName = ''
    if ($cfg -and $cfg.MachineName) { $machineName = ([string]$cfg.MachineName).Trim() }
    $machineBad = ($machineName -eq '') -or ($machineName.IndexOfAny([System.IO.Path]::GetInvalidFileNameChars()) -ge 0)

    if ($server -eq '') {
        Warn-Once 'server' 'Server path is blank: nothing is sent. Set it in CLO1A.exe.'
    }
    elseif ($machineBad) {
        Warn-Once 'machine' 'Machine name is blank or not valid: nothing is sent. Set it in CLO1A.exe.'
    }
    elseif (-not (Test-Path -LiteralPath $server)) {
        Warn-Once 'server' ('Server path is not reachable: ' + $server)
    }
    else {
        $serverRoot = Join-Path $server 'CLO1A'
        $active  = @()
        $changed = $false

        foreach ($k in $Kinds) {
            $base = ''
            $val = $cfg.($k.Key)
            if ($val) { $base = ([string]$val).Trim() }
            if ($base -eq '') { continue }                                   # blank = skipped
            if (-not (Test-Path -LiteralPath $base)) { Warn-Once $k.Name ($k.Name + ' path not found: ' + $base); continue }
            $active += $k.Name

            if (Test-Path -LiteralPath $base -PathType Leaf) {
                # the path is one file
                $folder = Split-Path -Parent $base
                $files = @(Get-Item -LiteralPath $base | Where-Object { $_.Length -gt 0 })
            } else {
                $folder = Resolve-Folder $base ([bool]$k.YearMonth)
                $files = @(Get-ChildItem -LiteralPath $folder -File -Recurse:([bool]$k.Recurse) |
                    Where-Object { $_.Name -notlike '~$*' -and $_.Extension -ine '.tmp' -and $_.Extension -ine '.clo1a_tmp' -and ($_.Length -gt 0 -or $_.Extension -ieq '.dat') })
            }
            $sorted = @($files | Sort-Object LastWriteTime -Descending)

            # first time for this path: remember what is already there, send only the newest file
            $sk = $machineName + ':' + $k.Name                                # state is per machine name and kind
            $marker = '#' + $sk + '|' + $base
            if (-not $state.ContainsKey($marker)) {
                $state[$marker] = '1'
                foreach ($f in $sorted) { $state[$sk + '|' + $f.FullName] = [string]$f.Length + '|' + [string]$f.LastWriteTimeUtc.Ticks }
                if ($sorted.Count -gt 0) { $state.Remove($sk + '|' + $sorted[0].FullName) }
                $changed = $true
            }

            foreach ($f in $sorted) {
                $key = $sk + '|' + $f.FullName
                $sig = [string]$f.Length + '|' + [string]$f.LastWriteTimeUtc.Ticks
                $live = ($k.Name -ne 'MASTER') -and (Test-LotDat $f)
                if (-not $live -and $f.Length -eq 0) { continue }
                if ($live) { $sig = [string](Get-LiveLength $f.FullName) + '|' + [string]$f.LastWriteTimeUtc.Ticks }
                if ($state.ContainsKey($key) -and $state[$key] -eq $sig) { continue }
                if ($live) {
                    if ($lotSentAt.ContainsKey($key) -and ((Get-Date) - $lotSentAt[$key]).TotalSeconds -lt 5) { continue }   # lot DAT: once every 5 seconds
                }
                elseif (((Get-Date) - $f.LastWriteTime).TotalSeconds -lt 5) { continue }      # still being written: next cycle
                $rel = $f.Name
                if ($k.Recurse -and -not (Test-Path -LiteralPath $base -PathType Leaf)) { $rel = $f.FullName.Substring($folder.TrimEnd('\').Length).TrimStart('\') }
                $rel = $f.LastWriteTime.ToString('yyyy-MM-dd') + '\' + $rel        # <Server>\CLO1A\<MachineName>\<KIND>\<date>\...
                if (Send-One $machineName $k.Name $f $rel $serverRoot) {
                    $machine = $machineName                                          # MACHINE column = the machine name set in CLO1A.exe
                    $firstSend = -not $state.ContainsKey($key)
                    $state[$key] = $sig
                    $changed = $true
                    if ($live) { $lotSentAt[$key] = Get-Date; if (-not $firstSend) { continue } }   # lot DAT updates are logged once only
                    Add-Manifest $k.Name $machine $f $rel $serverRoot
                    Write-Log ("Sent {0}\{1} (machine: {2})" -f $k.Name, $rel, $(if ($machine) { $machine } else { '-' }))
                }
            }
        }

        if ($changed) { Save-State }

        try {
            $sd = Join-Path $serverRoot '_status'
            New-Item -ItemType Directory -Force -Path $sd | Out-Null
            Set-Content -LiteralPath (Join-Path $sd ($pc + '.txt')) -Value @(('Interval=' + $interval), ('Kinds=' + ($active -join ',')), ('Machine=' + $machineName)) -Encoding UTF8
        } catch { }

        # SRV-02: settings (settings\CLO1A_settings.json, update.cfg) and sync.log -> <Server>\CLO1A\_saving\<PC>\ (at most every 15 seconds)
        if (((Get-Date) - $lastMirror).TotalSeconds -ge 15) {
            $lastMirror = Get-Date
            if (Test-Path -LiteralPath $settingsFile) { [void](Copy-ToServerSaving $settingsFile $serverRoot 'settings\CLO1A_settings.json') }
            $settingsDir = Join-Path $appData 'settings'
            if (Test-Path -LiteralPath $settingsDir) {
                foreach ($sf in @(Get-ChildItem -LiteralPath $settingsDir -File)) {
                    if ($sf.Name -ieq 'CLO1A_settings.json' -or $sf.Name -like '~$*' -or $sf.Name -like '*.tmp' -or $sf.Name -like '*.part') { continue }
                    [void](Copy-ToServerSaving $sf.FullName $serverRoot ('settings\' + $sf.Name))
                }
            }
            if (Test-Path -LiteralPath $logFile) { [void](Copy-ToServerSaving $logFile $serverRoot 'sync.log') }
        }
    }

    Start-Sleep -Seconds $interval
}
