# machine_status_detector.ps1  (launched by machine_status_detector.bat)
# Purpose: keep watching Data source 1, 2, 3 and 4 of the BMWW Settings.
# When a new or changed CSV appears and BMWW is NOT running, open it (BMWW.exe --auto).
# When BMWW is already running, its built-in detector does the work (status, auto focus, auto correl),
# so this script does nothing in that case. It only reads files; it never writes to the data sources.
# AUTO LOT TRACKING: also opens BMWW when a window in Settings > Auto lot tracking appears while BMWW is closed.
param([int]$Interval = 15, [int]$WindowInterval = 2)

$ErrorActionPreference = 'SilentlyContinue'
$here    = Split-Path -Parent $MyInvocation.MyCommand.Path
$exe     = Join-Path $here 'BMWW.exe'
$appData = Join-Path $env:APPDATA 'BMWW'
$dir     = Join-Path $appData 'StatusDetector'
New-Item -ItemType Directory -Force -Path $dir | Out-Null
$stampFile = Join-Path $dir 'stamp.txt'
$logFile   = Join-Path $dir 'detector.log'
$beatFile  = Join-Path $dir 'heartbeat.txt'

# only one watcher at a time
$mutex = New-Object System.Threading.Mutex($false, 'Local\BMWW.StatusDetector')
if (-not $mutex.WaitOne(0)) { exit 0 }

function Write-Log([string]$text) {
    Add-Content -LiteralPath $logFile -Value ("{0}  {1}" -f (Get-Date -Format 'yyyy-MM-dd hh:mm:ss tt'), $text)
    if ((Get-Item -LiteralPath $logFile).Length -gt 500KB) { Set-Content -LiteralPath $logFile -Value '' }
}

function Get-Settings {
    # BMWW_settings.json sits in the Saving path; %APPDATA%\BMWW\location.txt points to it
    $pointer = Join-Path $appData 'location.txt'
    $json = $null
    if (Test-Path -LiteralPath $pointer) {
        $savingPath = (Get-Content -LiteralPath $pointer -Raw).Trim()
        $f = Join-Path $savingPath 'BMWW_settings.json'
        if (Test-Path -LiteralPath $f) { $json = Get-Content -LiteralPath $f -Raw | ConvertFrom-Json }
    }
    return $json
}

function Get-Sources {
    $json = Get-Settings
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

Add-Type -TypeDefinition @'
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
public static class BmwwWindows {
    delegate bool EnumProc(IntPtr h, IntPtr p);
    [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc cb, IntPtr p);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr h, StringBuilder s, int max);
    public static string[] Titles() {
        List<string> list = new List<string>();
        EnumWindows(delegate(IntPtr h, IntPtr p) {
            if (IsWindowVisible(h)) {
                StringBuilder sb = new StringBuilder(512);
                if (GetWindowText(h, sb, sb.Capacity) > 0) list.Add(sb.ToString());
            }
            return true;
        }, IntPtr.Zero);
        return list.ToArray();
    }
}
'@

# true when a visible window title contains one of the Auto lot tracking titles (blank setting = OFF)
function Test-AutoLotWindow {
    $json = Get-Settings
    if ($null -eq $json -or -not $json.AutoLotWindows) { return $false }
    $keys = @($json.AutoLotWindows -split '[;\r\n]' | ForEach-Object { $_.Trim() } | Where-Object { $_ })
    foreach ($title in [BmwwWindows]::Titles()) {
        foreach ($key in $keys) {
            if ($title.IndexOf($key, [StringComparison]::OrdinalIgnoreCase) -ge 0) { return $true }
        }
    }
    return $false
}

# the main BMWW app only: the Monitor and the background updaters are also BMWW.exe
function Test-BmwwOpen {
    $procs = @(Get-CimInstance Win32_Process -Filter "Name='BMWW.exe'" |
        Where-Object { $_.CommandLine -notmatch '--(monitor|endorsement-updater|restyle-excel)' })
    return $procs.Count -gt 0
}

Write-Log "Started. Checking every $Interval seconds (Auto lot window: every $WindowInterval seconds)."
$windowWasOpen = $false
$nextFileCheck = Get-Date
while ($true) {
    Set-Content -LiteralPath $beatFile -Value (Get-Date -Format 'yyyy-MM-dd HH:mm:ss')
    # open BMWW once each time the Auto lot window appears
    $windowOpen = Test-AutoLotWindow
    if ($windowOpen -and -not $windowWasOpen -and -not (Test-BmwwOpen) -and (Test-Path -LiteralPath $exe)) {
        Write-Log 'Auto lot window detected and BMWW is closed: opening it.'
        Start-Process -FilePath $exe -ArgumentList '--auto'
    }
    $windowWasOpen = $windowOpen

    $sources = @()
    if ((Get-Date) -ge $nextFileCheck) {
        $nextFileCheck = (Get-Date).AddSeconds($Interval)
        $sources = @(Get-Sources)
    }
    if ($sources.Count -gt 0) {
        $stamp = ($sources | ForEach-Object { Get-Fingerprint $_ }) -join ';'
        $old = if (Test-Path -LiteralPath $stampFile) { (Get-Content -LiteralPath $stampFile -Raw).Trim() } else { '' }
        if ($stamp -ne $old) {
            Set-Content -LiteralPath $stampFile -Value $stamp
            $running = Test-BmwwOpen
            if ($old -ne '' -and -not $running -and (Test-Path -LiteralPath $exe)) {
                Write-Log 'New or changed file detected and BMWW is closed: opening it.'
                Start-Process -FilePath $exe -ArgumentList '--auto'
            }
        }
    }
    Start-Sleep -Seconds $WindowInterval
}
