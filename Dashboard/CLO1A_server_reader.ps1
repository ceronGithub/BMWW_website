# CLO1A_server_reader.ps1  (launched by CLO1A_server_reader.bat)
# Purpose: scan the CLO1A folder on the SERVER PATH every 2 seconds and keep a local copy of the send log and sender status
#   in   %APPDATA%\Dashboard\CLO1AReader\Cache      (_log\*.csv  and  _status\*.txt)
# The Dashboard CLO1A tab reads that local copy, so a slow or broken network cannot make the Dashboard lag.
# The Server path is asked by CLO1A_server_reader.bat and saved in   %APPDATA%\Dashboard\CLO1AReader\server_path.txt
# (if that file is missing, the Server path of the Dashboard Settings is used). It is read again on every round.
# It also copies the MASTER files (newest 3 date folders per machine) for the CLO1A tab > MASTER correlation.
# It only READS the server; it never writes, moves or deletes anything there. Only the local cache is written.
# Local files:  %APPDATA%\Dashboard\CLO1AReader\heartbeat.txt, status.json, reader.log
param([int]$Interval = 2)

$ErrorActionPreference = 'SilentlyContinue'
$appData      = Join-Path $env:APPDATA 'Dashboard'
$readerDir    = Join-Path $appData 'CLO1AReader'
$cacheDir     = Join-Path $readerDir 'Cache'
New-Item -ItemType Directory -Force -Path $readerDir | Out-Null
New-Item -ItemType Directory -Force -Path $cacheDir  | Out-Null
$spFile       = Join-Path $readerDir 'server_path.txt'
$settingsFile = Join-Path $appData 'dashboard_settings.json'
$beatFile     = Join-Path $readerDir 'heartbeat.txt'
$statusFile   = Join-Path $readerDir 'status.json'
$logFile      = Join-Path $readerDir 'reader.log'
if ($Interval -lt 1) { $Interval = 1 }

# only one reader at a time
$mutex = New-Object System.Threading.Mutex($false, 'Local\BMWW.DashboardClo1aReader')
if (-not $mutex.WaitOne(0)) { exit 0 }

function Write-Log([string]$text) {
    Add-Content -LiteralPath $logFile -Value ("{0}  {1}" -f (Get-Date -Format 'yyyy-MM-dd hh:mm:ss tt'), $text)
    if ((Get-Item -LiteralPath $logFile).Length -gt 500KB) { Set-Content -LiteralPath $logFile -Value '' }
}

function Beat { Set-Content -LiteralPath $beatFile -Value (Get-Date -Format 'yyyy-MM-dd HH:mm:ss') }

function Get-ServerPath {
    if (Test-Path -LiteralPath $spFile) {
        $t = (Get-Content -LiteralPath $spFile -Encoding UTF8 -TotalCount 1)
        if ($t -and ([string]$t).Trim().Length -gt 0) { return ([string]$t).Trim().Trim('"') }
    }
    if (Test-Path -LiteralPath $settingsFile) {
        $j = Get-Content -LiteralPath $settingsFile -Raw -Encoding UTF8 | ConvertFrom-Json
        if ($j -and $j.ServerPath -and ([string]$j.ServerPath).Trim().Length -gt 0) { return ([string]$j.ServerPath).Trim() }
    }
    return ''
}

# status.json is replaced atomically: the Dashboard never reads a half-written file
$script:lastOk = $null
function Save-Status([string]$server, [bool]$reachable, [bool]$hasRoot, [string]$err, [int]$copied) {
    $o = [ordered]@{
        UpdatedAt  = (Get-Date).ToString('yyyy-MM-ddTHH:mm:ss')
        ServerPath = $server
        Reachable  = $reachable
        HasRoot    = $hasRoot
        LastOkAt   = $(if ($script:lastOk) { $script:lastOk.ToString('yyyy-MM-ddTHH:mm:ss') } else { $null })
        Copied     = $copied
        Error      = $err
    }
    $tmp = $statusFile + '.tmp'
    [System.IO.File]::WriteAllText($tmp, (ConvertTo-Json -InputObject $o), (New-Object System.Text.UTF8Encoding($false)))
    Move-Item -LiteralPath $tmp -Destination $statusFile -Force
}

# Copy one file when it is new or changed (source opened with FileShare.ReadWrite: a file that is still being written can be read).
# Copies to a temp file first, then replaces: the Dashboard never reads a half copy. Returns 1 when something was copied.
function Sync-File([string]$src, [string]$dst) {
    $s = New-Object System.IO.FileInfo($src)
    $d = New-Object System.IO.FileInfo($dst)
    if ($d.Exists -and $d.Length -eq $s.Length -and $d.LastWriteTimeUtc -eq $s.LastWriteTimeUtc) { return 0 }
    $dir = Split-Path -Parent $dst
    if (-not (Test-Path -LiteralPath $dir)) { New-Item -ItemType Directory -Force -Path $dir | Out-Null }
    $tmp = Join-Path $dir ('~' + (Split-Path -Leaf $dst) + '.tmp')
    $stamp = $s.LastWriteTimeUtc
    $in = $null; $out = $null
    try {
        $in  = New-Object System.IO.FileStream($src, 'Open', 'Read', 'ReadWrite')
        $out = New-Object System.IO.FileStream($tmp, 'Create', 'Write', 'None')
        $in.CopyTo($out)
        $out.Dispose(); $out = $null
        $in.Dispose();  $in = $null
        (New-Object System.IO.FileInfo($tmp)).LastWriteTimeUtc = $stamp
        Move-Item -LiteralPath $tmp -Destination $dst -Force
        return 1
    }
    catch {
        if ($out) { $out.Dispose() }
        if ($in)  { $in.Dispose() }
        Remove-Item -LiteralPath $tmp -Force
        throw
    }
}

# Copy the files of one server folder to the cache and remove the cached files that are no longer on the server.
function Sync-Folder([string]$srcDir, [string]$dstDir, [string]$filter) {
    $n = 0
    $names = @{}
    if (Test-Path -LiteralPath $srcDir) {
        foreach ($f in @(Get-ChildItem -LiteralPath $srcDir -File -Filter $filter | Where-Object { $_.Name -notlike '~$*' })) {
            $names[$f.Name.ToLowerInvariant()] = $true
            try { $n += Sync-File $f.FullName (Join-Path $dstDir $f.Name) }
            catch { Write-Log ("Copy failed ({0}): {1}" -f $f.FullName, $_.Exception.Message) }
        }
        if (Test-Path -LiteralPath $dstDir) {
            foreach ($c in @(Get-ChildItem -LiteralPath $dstDir -File -Filter $filter)) {
                if (-not $names.ContainsKey($c.Name.ToLowerInvariant())) { Remove-Item -LiteralPath $c.FullName -Force }
            }
        }
    }
    return $n
}

# MASTER files (small, e.g. 12061AP07M1.DAT): <root>\<Machine>\MASTER\<yyyy-MM-dd>\* of the newest 3 date folders of each machine -> same layout in the cache.
# The Dashboard CLO1A tab > MASTER correlation reads them. Cached date folders that are older (or gone from the server) are removed.
function Sync-Masters([string]$root, [string]$cache, [int]$keepDays = 3) {
    $n = 0
    foreach ($m in @(Get-ChildItem -LiteralPath $root -Directory | Where-Object { $_.Name -notlike '_*' })) {
        $srcMaster = Join-Path $m.FullName 'MASTER'
        $dstMaster = Join-Path (Join-Path $cache $m.Name) 'MASTER'
        $keep = @{}
        if (Test-Path -LiteralPath $srcMaster) {
            foreach ($d in @(Get-ChildItem -LiteralPath $srcMaster -Directory | Sort-Object Name -Descending | Select-Object -First $keepDays)) {
                $keep[$d.Name.ToLowerInvariant()] = $true
                $n += Sync-Folder $d.FullName (Join-Path $dstMaster $d.Name) '*'
            }
        }
        if (Test-Path -LiteralPath $dstMaster) {
            foreach ($c in @(Get-ChildItem -LiteralPath $dstMaster -Directory)) {
                if (-not $keep.ContainsKey($c.Name.ToLowerInvariant())) { Remove-Item -LiteralPath $c.FullName -Recurse -Force }
            }
        }
    }
    return $n
}

# Lot DAT files (header "Start Wafer#:", plus the _RV.DAT pair): <root>\<Machine>\<KIND except MASTER>\<date>\... (newest 7 date folders)
# -> <cache>\<Machine>\LOT\<KIND>\<date>\...   The Dashboard CLO1A > Lot tracking reads them.
$script:isLot = @{}
function Test-LotDat([string]$path) {
    if ($script:isLot.ContainsKey($path)) { return $script:isLot[$path] }
    $fs = $null
    try {
        $fs = New-Object System.IO.FileStream($path, 'Open', 'Read', 'ReadWrite')
        $buf = New-Object byte[] 40
        $n = $fs.Read($buf, 0, 40)
        if ($n -lt 13) { return $false }
        $script:isLot[$path] = [System.Text.Encoding]::ASCII.GetString($buf, 0, $n).StartsWith('Start Wafer#:')
        return $script:isLot[$path]
    } catch { return $false } finally { if ($fs) { $fs.Dispose() } }
}

function Sync-Lots([string]$root, [string]$cache, [int]$keepDays = 7) {
    $n = 0
    foreach ($m in @(Get-ChildItem -LiteralPath $root -Directory | Where-Object { $_.Name -notlike '_*' })) {
        $dstLot = Join-Path (Join-Path $cache $m.Name) 'LOT'
        $keep = @{}
        foreach ($k in @(Get-ChildItem -LiteralPath $m.FullName -Directory | Where-Object { $_.Name -ne 'MASTER' })) {
            foreach ($d in @(Get-ChildItem -LiteralPath $k.FullName -Directory | Sort-Object Name -Descending | Select-Object -First $keepDays)) {
                foreach ($f in @(Get-ChildItem -LiteralPath $d.FullName -File -Recurse -Filter '*.DAT')) {
                    if (-not (Test-LotDat $f.FullName)) { continue }
                    $dst = Join-Path $dstLot $f.FullName.Substring($m.FullName.Length).TrimStart('\')
                    $keep[$dst.ToLowerInvariant()] = $true
                    try { $n += Sync-File $f.FullName $dst }
                    catch { Write-Log ("Copy failed ({0}): {1}" -f $f.FullName, $_.Exception.Message) }
                }
            }
        }
        if (Test-Path -LiteralPath $dstLot) {
            foreach ($c in @(Get-ChildItem -LiteralPath $dstLot -File -Recurse)) {
                if (-not $keep.ContainsKey($c.FullName.ToLowerInvariant())) { Remove-Item -LiteralPath $c.FullName -Force }
            }
        }
    }
    return $n
}

Write-Log "Started. Scanning the Server path every $Interval seconds."
$warned = ''
while ($true) {
    Beat
    $server = Get-ServerPath
    $copied = 0
    if ($server -eq '') {
        if ($warned -ne 'blank') { Write-Log 'Server path is blank. Run CLO1A_server_reader.bat and choose [7] Change Server path.'; $warned = 'blank' }
        Save-Status '' $false $false 'Server path is blank' 0
    }
    elseif (-not (Test-Path -LiteralPath $server)) {
        if ($warned -ne 'unreachable') { Write-Log ('Server path is not reachable: ' + $server); $warned = 'unreachable' }
        Save-Status $server $false $false 'Server path is not reachable' 0
    }
    else {
        $root = Join-Path $server 'CLO1A'
        if (-not (Test-Path -LiteralPath $root)) {
            if ($warned -ne 'noroot') { Write-Log ('No CLO1A folder yet in: ' + $server); $warned = 'noroot' }
            $script:lastOk = Get-Date
            Save-Status $server $true $false '' 0
        }
        else {
            $warned = ''
            $copied += Sync-Folder (Join-Path $root '_log')    (Join-Path $cacheDir '_log')    '*.csv'
            $copied += Sync-Folder (Join-Path $root '_status') (Join-Path $cacheDir '_status') '*.txt'
            $copied += Sync-Masters $root $cacheDir
            $copied += Sync-Lots $root $cacheDir
            $script:lastOk = Get-Date
            Save-Status $server $true $true '' $copied
            if ($copied -gt 0) { Write-Log ("Copied {0} file(s) from {1}" -f $copied, $root) }
        }
    }
    Start-Sleep -Seconds $Interval
}
