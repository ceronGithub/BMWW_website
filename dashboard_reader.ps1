# dashboard_reader.ps1  (launched by dashboard_reader.bat)
# Purpose: keep reading the Data source set in the Dashboard Settings and write what it finds to
#   %APPDATA%\Dashboard\Reader\feed.json   (the Dashboard displays this file in its "Data source" tab).
# Data source files: [BARCODE]_[yyMMddHHmmss].csv (data) and [BARCODE]_[yyMMddHHmmss]_Time.csv (has the end time).
# One run = the data file + its _Time file. _Time file present = DONE, otherwise ONGOING.
# Average = average of L18, L19, L20 of the data file (same rule as the lot unit average of TDK-TPC).
# It only reads the Data source; it never writes, moves or deletes anything there.
param([int]$Interval = 0)

$ErrorActionPreference = 'SilentlyContinue'
$appData      = Join-Path $env:APPDATA 'Dashboard'
$dir          = Join-Path $appData 'Reader'
New-Item -ItemType Directory -Force -Path $dir | Out-Null
$settingsFile = Join-Path $appData 'dashboard_settings.json'
$feedFile     = Join-Path $dir 'feed.json'
$logFile      = Join-Path $dir 'reader.log'
$beatFile     = Join-Path $dir 'heartbeat.txt'
$inv          = [System.Globalization.CultureInfo]::InvariantCulture
$maxRuns      = 500

# only one reader at a time
$mutex = New-Object System.Threading.Mutex($false, 'Local\TDK-TPC.DashboardReader')
if (-not $mutex.WaitOne(0)) { exit 0 }

function Write-Log([string]$text) {
    Add-Content -LiteralPath $logFile -Value ("{0}  {1}" -f (Get-Date -Format 'yyyy-MM-dd hh:mm:ss tt'), $text)
    if ((Get-Item -LiteralPath $logFile).Length -gt 500KB) { Set-Content -LiteralPath $logFile -Value '' }
}

# Settings are read again on every round, so a change in the Dashboard Settings applies without restarting this reader
function Get-Settings {
    $s = [pscustomobject]@{ DataSource = ''; Interval = 15; LookbackDays = 7 }
    if (Test-Path -LiteralPath $settingsFile) {
        $j = Get-Content -LiteralPath $settingsFile -Raw | ConvertFrom-Json
        if ($j) {
            if ($j.DataSource) { $s.DataSource = ([string]$j.DataSource).Trim() }
            if ($j.ReaderIntervalSeconds -ge 5 -and $j.ReaderIntervalSeconds -le 120) { $s.Interval = [int]$j.ReaderIntervalSeconds }
            if ($j.LookbackDays -ge 1 -and $j.LookbackDays -le 90) { $s.LookbackDays = [int]$j.LookbackDays }
        }
    }
    if ($Interval -ge 5 -and $Interval -le 120) { $s.Interval = $Interval }
    return $s
}

# open with FileShare.ReadWrite so a file that the measurement machine is still writing can be read
function Get-Average([string]$path) {
    $fs = $null; $sr = $null
    try {
        $fs = New-Object System.IO.FileStream($path, 'Open', 'Read', 'ReadWrite')
        $sr = New-Object System.IO.StreamReader($fs)
        $lines = @()
        for ($i = 0; $i -lt 20 -and -not $sr.EndOfStream; $i++) { $lines += $sr.ReadLine() }
        if ($lines.Count -lt 20) { return $null }
        $vals = @()
        foreach ($i in 17..19) {
            $cols = $lines[$i].Split(',')
            if ($cols.Count -gt 11) {
                $v = 0.0
                $txt = $cols[11].Trim().Trim('"')
                if ([double]::TryParse($txt, [System.Globalization.NumberStyles]::Float, $inv, [ref]$v)) { $vals += $v }
            }
        }
        if ($vals.Count -eq 0) { return $null }
        return [math]::Round(($vals | Measure-Object -Average).Average, 4)
    }
    catch { return $null }
    finally { if ($sr) { $sr.Dispose() }; if ($fs) { $fs.Dispose() } }
}

function Get-Fingerprint([string]$path, [int]$days) {
    if (-not (Test-Path -LiteralPath $path)) { return "$path|$days|unreachable" }
    $files = @(Get-ChildItem -LiteralPath $path -Filter *.csv -File)
    if ($files.Count -eq 0) { return "$path|$days|0|0" }
    $newest = ($files | Measure-Object -Property LastWriteTimeUtc -Maximum).Maximum
    return "$path|$days|{0}|{1}" -f $files.Count, $newest.Ticks
}

$avgCache = @{}
$rx = '^(?<bc>.+)_(?<ts>\d{12})(?<time>_Time)?\.csv$'

function Build-Feed($settings) {
    $path = $settings.DataSource
    $feed = [ordered]@{
        UpdatedAt  = (Get-Date).ToString('yyyy-MM-ddTHH:mm:ss')
        DataSource = $path
        Reachable  = $false
        Count      = 0
        Entries    = @()
    }
    if ($path -eq '' -or -not (Test-Path -LiteralPath $path)) { return $feed }
    $feed.Reachable = $true

    $cutoff = (Get-Date).AddDays(-$settings.LookbackDays)
    $runs = @{}
    foreach ($f in (Get-ChildItem -LiteralPath $path -Filter *.csv -File)) {
        if ($f.LastWriteTime -lt $cutoff) { continue }
        if (-not ($f.Name -match $rx)) { continue }
        $bc = $Matches['bc']; $ts = $Matches['ts']; $isTime = [bool]$Matches['time']
        $key = "$bc`_$ts"
        if (-not $runs.ContainsKey($key)) {
            $started = $null
            try { $started = [datetime]::ParseExact($ts, 'yyMMddHHmmss', $inv).ToString('yyyy-MM-ddTHH:mm:ss') } catch { }
            $runs[$key] = [ordered]@{
                Barcode = $bc; Stamp = $ts; Time = $started; File = ''; Complete = $false
                Average = $null; SizeKb = 0; Modified = $null
            }
        }
        $r = $runs[$key]
        $mod = $f.LastWriteTime.ToString('yyyy-MM-ddTHH:mm:ss')
        if ($null -eq $r.Modified -or $mod -gt $r.Modified) { $r.Modified = $mod }
        if ($isTime) { $r.Complete = $true }
        else {
            $r.File = $f.Name
            $r.SizeKb = [math]::Round($f.Length / 1KB, 1)
            $ck = "{0}|{1}" -f $f.FullName, $f.LastWriteTimeUtc.Ticks
            if (-not $avgCache.ContainsKey($ck)) { $avgCache[$ck] = Get-Average $f.FullName }
            $r.Average = $avgCache[$ck]
        }
    }
    if ($avgCache.Count -gt 5000) { $avgCache.Clear() }

    $list = @($runs.Values | Sort-Object { if ($_.Time) { $_.Time } else { $_.Modified } } -Descending | Select-Object -First $maxRuns)
    $feed.Entries = $list
    $feed.Count = $list.Count
    return $feed
}

function Save-Feed($feed) {
    # write to a temp file first, then replace: the Dashboard never reads a half-written file
    $json = ConvertTo-Json -InputObject $feed -Depth 5
    $tmp = $feedFile + '.tmp'
    [System.IO.File]::WriteAllText($tmp, $json, (New-Object System.Text.UTF8Encoding($false)))
    Move-Item -LiteralPath $tmp -Destination $feedFile -Force
}

Write-Log 'Started.'
$last = ''
while ($true) {
    Set-Content -LiteralPath $beatFile -Value (Get-Date -Format 'yyyy-MM-dd HH:mm:ss')
    try {
        $s = Get-Settings
        $fp = Get-Fingerprint $s.DataSource $s.LookbackDays
        if ($s.DataSource -eq '') { $fp = 'no-source' }
        if ($fp -ne $last -or -not (Test-Path -LiteralPath $feedFile)) {
            $feed = Build-Feed $s
            Save-Feed $feed
            $last = $fp
            Write-Log ("Feed updated: {0} runs (Data source: {1})" -f $feed.Count, $(if ($s.DataSource) { $s.DataSource } else { 'not set' }))
        }
    }
    catch { Write-Log ("Error: " + $_.Exception.Message) }

    # keep the heartbeat fresh (every 5 s) while waiting for the next round: the Dashboard uses it to show Running / Not running
    $wait = if ($s) { $s.Interval } else { 15 }
    for ($t = 0; $t -lt $wait; $t += 5) {
        Start-Sleep -Seconds 5
        Set-Content -LiteralPath $beatFile -Value (Get-Date -Format 'yyyy-MM-dd HH:mm:ss')
    }
}
