# machine_status_detector.ps1  (launched by machine_status_detector.bat)
# Purpose: keep watching Data source 1, 2, 3 and 4 of the TDK-TPC Settings.
# When a new or changed CSV appears and TDK-TPC is NOT running, open it (TDK-TPC.exe --auto).
# When TDK-TPC is already running, its built-in detector does the work (status, auto focus, auto correl),
# so this script does nothing in that case. It only reads files; it never writes to the data sources.
param([int]$Interval = 15)

$ErrorActionPreference = 'SilentlyContinue'
$here    = Split-Path -Parent $MyInvocation.MyCommand.Path
$exe     = Join-Path $here 'TDK-TPC.exe'
$appData = Join-Path $env:APPDATA 'Slider_lapping'
$dir     = Join-Path $appData 'StatusDetector'
New-Item -ItemType Directory -Force -Path $dir | Out-Null
$stampFile = Join-Path $dir 'stamp.txt'
$logFile   = Join-Path $dir 'detector.log'
$beatFile  = Join-Path $dir 'heartbeat.txt'

# only one watcher at a time
$mutex = New-Object System.Threading.Mutex($false, 'Local\TDK-TPC.StatusDetector')
if (-not $mutex.WaitOne(0)) { exit 0 }

function Write-Log([string]$text) {
    Add-Content -LiteralPath $logFile -Value ("{0}  {1}" -f (Get-Date -Format 'yyyy-MM-dd hh:mm:ss tt'), $text)
    if ((Get-Item -LiteralPath $logFile).Length -gt 500KB) { Set-Content -LiteralPath $logFile -Value '' }
}

function Get-Sources {
    # Slider_lapping_settings.json sits in the Saving path; %APPDATA%\Slider_lapping\location.txt points to it
    $pointer = Join-Path $appData 'location.txt'
    $json = $null
    if (Test-Path -LiteralPath $pointer) {
        $savingPath = (Get-Content -LiteralPath $pointer -Raw).Trim()
        $f = Join-Path $savingPath 'Slider_lapping_settings.json'
        if (Test-Path -LiteralPath $f) { $json = Get-Content -LiteralPath $f -Raw | ConvertFrom-Json }
    }
    if ($null -eq $json) { return @() }
    return @($json.DataSource1, $json.DataSource2, $json.DataSource3, $json.DataSource4) | Where-Object { $_ -and $_.Trim().Length -gt 0 }
}

function Get-Fingerprint([string]$path) {
    if (-not (Test-Path -LiteralPath $path)) { return '' }
    # csv files, plus subfolders (Data source 2 / 3 may use a new folder per lot)
    $files = @(Get-ChildItem -LiteralPath $path | Where-Object { $_.PSIsContainer -or $_.Extension -ieq '.csv' })
    if ($files.Count -eq 0) { return '0|0' }
    $newest = ($files | Measure-Object -Property LastWriteTimeUtc -Maximum).Maximum
    return '{0}|{1}' -f $files.Count, $newest.Ticks
}

Write-Log "Started. Checking every $Interval seconds."
while ($true) {
    Set-Content -LiteralPath $beatFile -Value (Get-Date -Format 'yyyy-MM-dd HH:mm:ss')
    $sources = Get-Sources
    if ($sources.Count -gt 0) {
        $stamp = ($sources | ForEach-Object { Get-Fingerprint $_ }) -join ';'
        $old = if (Test-Path -LiteralPath $stampFile) { (Get-Content -LiteralPath $stampFile -Raw).Trim() } else { '' }
        if ($stamp -ne $old) {
            Set-Content -LiteralPath $stampFile -Value $stamp
            $running = @(Get-Process -Name 'TDK-TPC' -ErrorAction SilentlyContinue).Count -gt 0
            if ($old -ne '' -and -not $running -and (Test-Path -LiteralPath $exe)) {
                Write-Log 'New or changed file detected and TDK-TPC is closed: opening it.'
                Start-Process -FilePath $exe -ArgumentList '--auto'
            }
        }
    }
    Start-Sleep -Seconds $Interval
}
