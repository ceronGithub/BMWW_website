# clo1a_status_detector.ps1  (launched by clo1a_status_detector.bat)
# Purpose: watch the CLO1A sender (clo1a_sync) and report its status: Running / Stopped.
#   - Running = clo1a_sync.ps1 updated its heartbeat.txt within the last 60 seconds. Otherwise Stopped.
#   - Also reports if CLO1A.exe (the settings window) is open or closed.
# Written (every cycle, only when something changed or every 15 seconds):
#   <Saving path>\status.txt                         local copy (the Saving path is set by the user in CLO1A.exe)
#   <Server>\CLO1A\_status\<PC>.detect.txt           read by the Dashboard CLO1A tab (shows running / stopped)
#   <Server>\CLO1A\_saving\<PC>\status.txt          SRV-02: copy of status.txt (Saving path -> Server). It is copied here, not by clo1a_sync, because only the detector knows when the sender is stopped.
# Own files (detector_heartbeat.txt, detector.log) are also in the Saving path (default %APPDATA%\CLO1A).
# It only reads clo1a_sync's files; it never changes or deletes the sources and never touches sent files.
param([int]$Interval = 5)

$ErrorActionPreference = 'SilentlyContinue'
$pc = $env:COMPUTERNAME

# Saving path: same rule as clo1a_sync.ps1 (pointer file saving_path.txt always stays in %APPDATA%\CLO1A; blank = default)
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
    $script:syncBeat     = Join-Path $script:appData 'heartbeat.txt'            # written by clo1a_sync.ps1
    $script:detBeat      = Join-Path $script:appData 'detector_heartbeat.txt'   # written by this script
    $script:logFile      = Join-Path $script:appData 'detector.log'
    $script:statusFile   = Join-Path $script:appData 'status.txt'
}
Set-Paths

# only one detector at a time
$mutex = New-Object System.Threading.Mutex($false, 'Local\CLO1A.StatusDetector')
if (-not $mutex.WaitOne(0)) { exit 0 }

function Write-Log([string]$text) {
    Add-Content -LiteralPath $logFile -Value ("{0}  {1}" -f (Get-Date -Format 'yyyy-MM-dd hh:mm:ss tt'), $text)
    if ((Get-Item -LiteralPath $logFile).Length -gt 500KB) { Set-Content -LiteralPath $logFile -Value '' }
}

# SRV-02: copy of status.txt on the Server: <Server>\CLO1A\_saving\<PC>\status.txt. Temporary .part name first, then rename; only if changed; nothing is deleted on the Server.
$lastMirrorWarn = [datetime]::MinValue
function Copy-StatusToServerSaving([string]$src, [string]$server) {
    $tmp = $null
    try {
        $dir = Join-Path (Join-Path (Join-Path $server 'CLO1A') '_saving') $pc
        New-Item -ItemType Directory -Force -Path $dir -ErrorAction Stop | Out-Null
        $dest = Join-Path $dir 'status.txt'
        $si = Get-Item -LiteralPath $src -ErrorAction Stop
        if (Test-Path -LiteralPath $dest) {
            $di = Get-Item -LiteralPath $dest -ErrorAction Stop
            if ($di.Length -eq $si.Length -and [math]::Abs(($di.LastWriteTimeUtc - $si.LastWriteTimeUtc).TotalSeconds) -le 2) { return }
        }
        $tmp = $dest + '.' + [guid]::NewGuid().ToString('N').Substring(0, 6) + '.part'
        Copy-Item -LiteralPath $src -Destination $tmp -ErrorAction Stop
        (Get-Item -LiteralPath $tmp -ErrorAction Stop).LastWriteTimeUtc = $si.LastWriteTimeUtc
        Move-Item -LiteralPath $tmp -Destination $dest -Force -ErrorAction Stop
        $tmp = $null
    } catch {
        if (((Get-Date) - $script:lastMirrorWarn).TotalMinutes -gt 10) { $script:lastMirrorWarn = Get-Date; Write-Log ('Could not copy status.txt to the server Saving folder: ' + $_.Exception.Message) }
    } finally {
        if ($tmp) { try { if ([System.IO.File]::Exists($tmp)) { [System.IO.File]::Delete($tmp) } } catch { } }
    }
}

Write-Log "Started. Checking every $Interval seconds. Saving path: $appData"
$cfg = $null
$lastSig = ''
$lastServerWrite = [datetime]::MinValue
$lastServerWarn = [datetime]::MinValue

while ($true) {
    Set-Paths
    Set-Content -LiteralPath $detBeat -Value (Get-Date -Format 'yyyy-MM-dd HH:mm:ss')

    # keep the last good settings if the file cannot be read for a moment
    if (Test-Path -LiteralPath $settingsFile) {
        try {
            $newCfg = Get-Content -LiteralPath $settingsFile -Raw -Encoding UTF8 | ConvertFrom-Json
            if ($newCfg) { $cfg = $newCfg }
        } catch { }
    }
    $server = ''
    if ($cfg -and $cfg.ServerPath) { $server = ([string]$cfg.ServerPath).Trim() }
    $machine = ''
    if ($cfg -and $cfg.MachineName) { $machine = ([string]$cfg.MachineName).Trim() }

    # ---- detect ----
    $syncRunning = $false
    $lastBeat = ''
    if (Test-Path -LiteralPath $syncBeat) {
        $t = (Get-Item -LiteralPath $syncBeat).LastWriteTime
        $lastBeat = $t.ToString('yyyy-MM-dd HH:mm:ss')
        if (((Get-Date) - $t).TotalSeconds -lt 60) { $syncRunning = $true }
    }
    $state = if ($syncRunning) { 'Running' } else { 'Stopped' }
    $exe = if (@(Get-Process -Name 'CLO1A' -ErrorAction SilentlyContinue).Count -gt 0) { 'Open' } else { 'Closed' }

    $sig = $state + '|' + $exe + '|' + $machine
    $changed = ($sig -ne $lastSig)
    if ($changed) {
        Write-Log ("Sync: {0}   CLO1A.exe: {1}   Machine: {2}" -f $state, $exe, $(if ($machine) { $machine } else { '-' }))
        $lastSig = $sig
    }

    $lines = @(
        ('Sync=' + $state),
        ('Machine=' + $machine),
        ('Exe=' + $exe),
        ('LastBeat=' + $lastBeat),
        ('Detected=' + (Get-Date -Format 'yyyy-MM-dd HH:mm:ss')),
        ('Interval=' + $Interval)
    )
    Set-Content -LiteralPath $statusFile -Value $lines -Encoding UTF8

    # ---- report to the server (for the Dashboard): when changed, or every 15 seconds ----
    if ($server -ne '' -and ($changed -or ((Get-Date) - $lastServerWrite).TotalSeconds -ge 15)) {
        if (Test-Path -LiteralPath $server) {
            try {
                $sd = Join-Path (Join-Path $server 'CLO1A') '_status'
                New-Item -ItemType Directory -Force -Path $sd -ErrorAction Stop | Out-Null
                $dest = Join-Path $sd ($pc + '.detect.txt')
                $tmp  = Join-Path $sd ($pc + '.detect.tmp')
                Set-Content -LiteralPath $tmp -Value $lines -Encoding UTF8 -ErrorAction Stop
                Move-Item -LiteralPath $tmp -Destination $dest -Force -ErrorAction Stop
                $lastServerWrite = Get-Date
                Copy-StatusToServerSaving $statusFile $server       # SRV-02
            } catch {
                if (((Get-Date) - $lastServerWarn).TotalMinutes -gt 10) { $lastServerWarn = Get-Date; Write-Log ('Could not write the status to the server: ' + $_.Exception.Message) }
            }
        }
        elseif (((Get-Date) - $lastServerWarn).TotalMinutes -gt 10) { $lastServerWarn = Get-Date; Write-Log ('Server path is not reachable: ' + $server) }
    }

    Start-Sleep -Seconds $Interval
}
