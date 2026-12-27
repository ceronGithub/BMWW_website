# BMWW_server_reader.ps1  (launched by BMWW_server_reader.bat)
# Purpose: keep reading the SERVER PATH (the one in the Dashboard Settings) in the background and keep a local copy of the
#   small files that the Dashboard needs, in   %APPDATA%\Dashboard\ServerCache
# The Dashboard then reads that local copy, so a slow or broken network connection can no longer make the Dashboard lag or error.
# If this reader is not running, the Dashboard shows a red "Reader not running" indication and reads the server directly (the old way).
# It only READS the server; it never writes, moves or deletes anything there. Only the local cache is written.
#
# Copied per machine (sender folder):  machine_status\*.json, lot_tracking\lot_tracking.json + group_overrides.json + row_edits.json,
#   master_unit\*.json, the newest Master / Calibration xlsx + png, and the trend / master trend png + xlsx.
# Copied once:  settings\shift_times.json
# Checked (not copied): settings\games_password.lock -> status.json GamesLock = SET / NOT_SET / UNKNOWN (no lock file = Games is locked)
# Local files:  %APPDATA%\Dashboard\ServerReader\heartbeat.txt, status.json, reader.log
param([int]$Interval = 2)

$ErrorActionPreference = 'SilentlyContinue'
$appData      = Join-Path $env:APPDATA 'Dashboard'
$readerDir    = Join-Path $appData 'ServerReader'
$cacheDir     = Join-Path $appData 'ServerCache'
New-Item -ItemType Directory -Force -Path $readerDir | Out-Null
New-Item -ItemType Directory -Force -Path $cacheDir  | Out-Null
$settingsFile = Join-Path $appData 'dashboard_settings.json'
$tdkMonitor   = Join-Path $env:APPDATA 'BMWW\monitor_settings.json'
$beatFile     = Join-Path $readerDir 'heartbeat.txt'
$statusFile   = Join-Path $readerDir 'status.json'
$logFile      = Join-Path $readerDir 'reader.log'
if ($Interval -lt 1) { $Interval = 1 }
if ($Interval -gt 60) { $Interval = 60 }

# only one reader at a time
$mutex = New-Object System.Threading.Mutex($false, 'Local\BMWW.DashboardServerReader')
if (-not $mutex.WaitOne(0)) { exit 0 }

function Write-Log([string]$text) {
    Add-Content -LiteralPath $logFile -Value ("{0}  {1}" -f (Get-Date -Format 'yyyy-MM-dd hh:mm:ss tt'), $text)
    if ((Get-Item -LiteralPath $logFile).Length -gt 500KB) { Set-Content -LiteralPath $logFile -Value '' }
}

function Beat { Set-Content -LiteralPath $beatFile -Value (Get-Date -Format 'yyyy-MM-dd HH:mm:ss') }

# the Server path is read again on every round, so a change in the Dashboard Settings applies without restarting this reader
function Get-ServerPath {
    foreach ($f in @($settingsFile, $tdkMonitor)) {
        if (Test-Path -LiteralPath $f) {
            $j = Get-Content -LiteralPath $f -Raw | ConvertFrom-Json
            if ($j -and $j.ServerPath -and ([string]$j.ServerPath).Trim().Length -gt 0) { return ([string]$j.ServerPath).Trim() }
        }
    }
    return ''
}

# status.json is replaced atomically: the Dashboard never reads a half-written file
$script:lastOk = $null
$script:lastErr = ''
$script:gamesLock = 'UNKNOWN'      # SET = may settings\games_password.lock sa server; NOT_SET = wala (LOCKED ang Games); UNKNOWN = hindi maabot ang server
function Save-Status($server, [bool]$busy, [datetime]$cycleStart, [bool]$reachable, [string]$err, [int]$copied) {
    $o = [ordered]@{
        UpdatedAt      = (Get-Date).ToString('yyyy-MM-ddTHH:mm:ss')
        ServerPath     = $server
        Reachable      = $reachable
        LastOkAt       = $(if ($script:lastOk) { $script:lastOk.ToString('yyyy-MM-ddTHH:mm:ss') } else { $null })
        Busy           = $busy
        CycleStartedAt = $cycleStart.ToString('yyyy-MM-ddTHH:mm:ss')
        Copied         = $copied
        GamesLock      = $script:gamesLock
        Error          = $err
    }
    $tmp = $statusFile + '.tmp'
    [System.IO.File]::WriteAllText($tmp, (ConvertTo-Json -InputObject $o), (New-Object System.Text.UTF8Encoding($false)))
    Move-Item -LiteralPath $tmp -Destination $statusFile -Force
}

# Copy one file from the server to the cache when it is new or changed. Opens the source with FileShare.ReadWrite so a file that is
# still being written (or open in Excel) can be read. Copies to a temp file first, then replaces: the Dashboard never reads a half copy.
# Returns 1 when something was copied, 0 when nothing changed.
function Sync-File([string]$src, [string]$dst) {
    $s = New-Object System.IO.FileInfo($src)
    $d = New-Object System.IO.FileInfo($dst)
    if (-not $s.Exists) {
        # the cached copy is removed only when the source folder itself can be seen (a network blink must not empty the cache)
        if ($d.Exists -and (Test-Path -LiteralPath (Split-Path -Parent $src))) { Remove-Item -LiteralPath $dst -Force }
        return 0
    }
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

# Copy every file of a folder that matches the filters (top level only) and remove the cached files that are no longer on the server.
function Sync-Folder([string]$srcDir, [string]$dstDir, [string[]]$filters, [scriptblock]$keep) {
    $n = 0
    $names = @{}
    if (Test-Path -LiteralPath $srcDir) {
        foreach ($f in @(Get-ChildItem -LiteralPath $srcDir -File | Where-Object { $_.Name -notlike '~$*' })) {
            $ok = $false
            foreach ($flt in $filters) { if ($f.Name -like $flt) { $ok = $true } }
            if (-not $ok) { continue }
            if ($keep -and -not (& $keep $f)) { continue }
            $names[$f.Name.ToLowerInvariant()] = $true
            $n += Sync-File $f.FullName (Join-Path $dstDir $f.Name)
        }
    }
    if ((Test-Path -LiteralPath $srcDir) -and (Test-Path -LiteralPath $dstDir)) {
        foreach ($c in @(Get-ChildItem -LiteralPath $dstDir -File)) {
            if ($c.Name -like '~*') { continue }
            $managed = $false
            foreach ($flt in $filters) { if ($c.Name -like $flt) { $managed = $true } }
            if ($managed -and -not $names.ContainsKey($c.Name.ToLowerInvariant())) { Remove-Item -LiteralPath $c.FullName -Force }
        }
    }
    return $n
}

# the newest xlsx and the newest png of a Master / Calibration folder (same rule as the Dashboard: no -compare.png, no ~$ temp files)
# Sheet3 #7: mula 2026-12-09, sine-save ng BMWW ang Master / Calibration sa subfolder (Correlation\Master\[yyyy-MM-dd]\[DS|NS]\...),
# at ang Dashboard ay naghahanap sa lahat ng subfolder. Dati, top level lang ang hinahanap dito, kaya naiwan ang cache sa huling
# flat na file at hindi na nag-update ang About machine/s > Master & Calibration. Ngayon: top level + ang 2 pinakabagong [yyyy-MM-dd]
# folder (para magaan sa network kahit marami nang araw), at kinokopya sa parehong relative path sa cache.
function Get-CorrelCandidates([string]$srcDir, [string]$filter) {
    $list = @(Get-ChildItem -LiteralPath $srcDir -Filter $filter -File)
    $days = @(Get-ChildItem -LiteralPath $srcDir -Directory | Where-Object { $_.Name -match '^\d{4}-\d{2}-\d{2}$' } | Sort-Object Name -Descending | Select-Object -First 2)
    foreach ($d in $days) { $list += @(Get-ChildItem -LiteralPath $d.FullName -Filter $filter -File -Recurse) }
    return $list
}
function Get-RecipeKey([string]$name) {
    $b = [System.IO.Path]::GetFileNameWithoutExtension($name)
    $i = $b.LastIndexOf('@')
    if ($i -ge 0) { return $b.Substring($i + 1).ToLowerInvariant() }
    return ''
}
function Sync-Newest([string]$srcDir, [string]$dstDir) {
    $n = 0
    $keepRel = @{}
    if (Test-Path -LiteralPath $srcDir) {
        $srcRoot = (Get-Item -LiteralPath $srcDir).FullName.TrimEnd('\') + '\'
        # Sheet5 #182: ang pinakabago KADA RECIPE (ang recipe ay nasa pangalan ng file: ...@[Recipe].xlsx / .png; walang @ = blangkong recipe)
        $x = @(Get-CorrelCandidates $srcDir '*.xlsx' | Where-Object { $_.Name -notlike '~$*' } | Group-Object { Get-RecipeKey $_.Name } | ForEach-Object { $_.Group | Sort-Object LastWriteTimeUtc -Descending | Select-Object -First 1 })
        $p = @(Get-CorrelCandidates $srcDir '*.png'  | Where-Object { $_.Name -notlike '*-compare.png' } | Group-Object { Get-RecipeKey $_.Name } | ForEach-Object { $_.Group | Sort-Object LastWriteTimeUtc -Descending | Select-Object -First 1 })
        foreach ($f in @($x + $p)) {
            if ($f) {
                $rel = $f.FullName.Substring($srcRoot.Length)
                $keepRel[$rel.ToLowerInvariant()] = $true
                $n += Sync-File $f.FullName (Join-Path $dstDir $rel)
                # history ng naunang FAIL na katabi ng xlsx
                $fails = [System.IO.Path]::ChangeExtension($f.FullName, '.fails')
                if (Test-Path -LiteralPath $fails) { $n += Sync-File $fails (Join-Path $dstDir ([System.IO.Path]::ChangeExtension($rel, '.fails'))) }
            }
        }
    }
    if ((Test-Path -LiteralPath $srcDir) -and (Test-Path -LiteralPath $dstDir)) {
        $dstRoot = (Get-Item -LiteralPath $dstDir).FullName.TrimEnd('\') + '\'
        foreach ($c in @(Get-ChildItem -LiteralPath $dstDir -File -Recurse)) {
            if ($c.Name -like '~*') { continue }
            $rel = $c.FullName.Substring($dstRoot.Length).ToLowerInvariant()
            if (($c.Extension -ieq '.xlsx' -or $c.Extension -ieq '.png') -and -not $keepRel.ContainsKey($rel)) { Remove-Item -LiteralPath $c.FullName -Force }
        }
        # mga walang laman na subfolder na naiwan sa cache (pinakamalalim muna)
        foreach ($d in @(Get-ChildItem -LiteralPath $dstDir -Directory -Recurse | Sort-Object { $_.FullName.Length } -Descending)) {
            if (-not (Get-ChildItem -LiteralPath $d.FullName -Force | Select-Object -First 1)) { Remove-Item -LiteralPath $d.FullName -Force }
        }
    }
    return $n
}

# S4-11: kapag wala pa ang trend_latest.xlsx sa Server, ang Dashboard ay gumagamit ng pinakabagong dated Excel ng Run Trend (trend\trend\[petsa]\trend-*.xlsx)
# para tunay na chart at data points pa rin ang ipakita (hindi png). Isa lang ang kinokopya (ang pinakabago); ang mas luma sa cache ay binubura.
function Sync-NewestDatedTrend([string]$srcDir, [string]$dstDir) {
    $n = 0
    if (-not (Test-Path -LiteralPath $srcDir)) { return $n }
    $srcRoot = (Get-Item -LiteralPath $srcDir).FullName.TrimEnd('\') + '\'
    $f = Get-ChildItem -LiteralPath $srcDir -Filter 'trend-*.xlsx' -File -Recurse | Where-Object { $_.Name -notlike '~*' } | Sort-Object LastWriteTimeUtc -Descending | Select-Object -First 1
    $keep = ''
    if ($f) {
        $rel = $f.FullName.Substring($srcRoot.Length)
        $keep = (Join-Path $dstDir $rel).ToLowerInvariant()
        $n += Sync-File $f.FullName (Join-Path $dstDir $rel)
    }
    if (Test-Path -LiteralPath $dstDir) {
        foreach ($c in @(Get-ChildItem -LiteralPath $dstDir -Filter 'trend-*.xlsx' -File -Recurse)) {
            if ($c.FullName.ToLowerInvariant() -ne $keep) { Remove-Item -LiteralPath $c.FullName -Force }
        }
    }
    return $n
}

# S6-07: dalawang pass para hindi maantala ang status ng isang machine ng mabigat na sync ng ibang machine.
# Pass 1 (mabilis): status, ongoing, master unit ng LAHAT ng machine. Pass 2 (mabigat): Master / Calibration, lot tracking, trend.
function Sync-SenderFast([string]$sd, [string]$cd) {
    $n = 0
    foreach ($rel in @('machine_status\machine_status.json', 'machine_status\ongoing.json', 'master_unit\master_unit.json', 'master_unit\master_unit_progress.json')) {
        $n += Sync-File (Join-Path $sd $rel) (Join-Path $cd $rel)
    }
    return $n
}

function Sync-SenderSlow([string]$sd, [string]$cd) {
    $n = 0
    # Master / Calibration muna (para ang Dashboard ang unang makakita ng bagong Master / Calibration, bago ang Endorsement), saka ang lot tracking at trend.
    $n += Sync-Newest (Join-Path $sd 'Correlation\Master')      (Join-Path $cd 'Correlation\Master')
    $n += Sync-Newest (Join-Path $sd 'Correlation\Calibration') (Join-Path $cd 'Correlation\Calibration')
    foreach ($rel in @('lot_tracking\lot_tracking.json', 'lot_tracking\group_overrides.json', 'lot_tracking\row_edits.json',
                       'machine_status\cleanup_next.json')) {
        $n += Sync-File (Join-Path $sd $rel) (Join-Path $cd $rel)
    }
    # trend and master trend: png, master_trend*.xlsx and trend_latest.xlsx (S4-11 native chart data) at the top of trend\, trend\trend and trend\master_trend
    foreach ($rel in @('trend', 'trend\trend', 'trend\master_trend')) {
        $n += Sync-Folder (Join-Path $sd $rel) (Join-Path $cd $rel) @('*.png', 'master_trend*.xlsx', 'trend_latest.xlsx') $null
    }
    $n += Sync-NewestDatedTrend (Join-Path $sd 'trend\trend') (Join-Path $cd 'trend\trend')
    # Sheet5 #182: kada recipe ay may sariling subfolder (trend\trend\[recipe], trend\master_trend\[recipe]); parehong files at patakaran
    foreach ($rel in @('trend\trend', 'trend\master_trend')) {
        $root = Join-Path $sd $rel
        if (-not (Test-Path -LiteralPath $root)) { continue }
        foreach ($d in @(Get-ChildItem -LiteralPath $root -Directory | Where-Object { $_.Name -notmatch '^\d{4}-\d{2}-\d{2}$' })) {
            $dst = Join-Path (Join-Path $cd $rel) $d.Name
            $n += Sync-Folder $d.FullName $dst @('*.png', 'master_trend*.xlsx', 'trend_latest.xlsx') $null
            if ($rel -eq 'trend\trend') { $n += Sync-NewestDatedTrend $d.FullName $dst }
        }
    }
    return $n
}

Write-Log "Started. Reading the Server path every $Interval seconds."
while ($true) {
    Beat
    $server = Get-ServerPath
    $start = Get-Date
    $copied = 0
    $err = ''
    $reachable = $false
    if ($server -eq '') { $script:gamesLock = 'UNKNOWN' }
    Save-Status $server $true $start $false '' 0
    try {
        if ($server -eq '') { $err = 'The Server path is not set in the Dashboard Settings.' }
        else {
            $senderRoot = Join-Path $server 'sender'
            if (-not (Test-Path -LiteralPath $senderRoot)) { $err = "Cannot reach the sender folder: $senderRoot" }
            else {
                $reachable = $true
                $seen = @{}
                $machines = @()
                foreach ($pc in @(Get-ChildItem -LiteralPath $senderRoot -Directory)) {
                    foreach ($sn in @(Get-ChildItem -LiteralPath $pc.FullName -Directory)) {
                        $key = $pc.Name + '\' + $sn.Name
                        $seen[$key.ToLowerInvariant()] = $true
                        $machines += ,@($key, $sn.FullName)
                    }
                }
                # S6-07: pass 1 = status / ongoing ng LAHAT ng machine (mabilis); pass 2 = mabibigat na file
                foreach ($m in $machines) {
                    try { $copied += Sync-SenderFast $m[1] (Join-Path $cacheDir ('sender\' + $m[0])) }
                    catch { Write-Log ("Error in {0}: {1}" -f $m[0], $_.Exception.Message); $err = "Could not copy " + $m[0] }
                }
                foreach ($m in $machines) {
                    try { $copied += Sync-SenderSlow $m[1] (Join-Path $cacheDir ('sender\' + $m[0])) }
                    catch { Write-Log ("Error in {0}: {1}" -f $m[0], $_.Exception.Message); $err = "Could not copy " + $m[0] }
                }
                # machines that no longer exist on the server are removed from the cache too (local files only)
                $cacheSender = Join-Path $cacheDir 'sender'
                if ($seen.Count -gt 0 -and (Test-Path -LiteralPath $cacheSender)) {
                    foreach ($pc in @(Get-ChildItem -LiteralPath $cacheSender -Directory)) {
                        foreach ($sn in @(Get-ChildItem -LiteralPath $pc.FullName -Directory)) {
                            if (-not $seen.ContainsKey(($pc.Name + '\' + $sn.Name).ToLowerInvariant())) { Remove-Item -LiteralPath $sn.FullName -Recurse -Force }
                        }
                    }
                }
                try { $copied += Sync-File (Join-Path $server 'settings\shift_times.json') (Join-Path $cacheDir 'settings\shift_times.json') }
                catch { Write-Log ("Error in shift_times.json: " + $_.Exception.Message) }
                # Games access (S4-25): read-only check of the lock file; no lock file = Games is LOCKED in the Dashboard
                try { $script:gamesLock = $(if (Test-Path -LiteralPath (Join-Path $server 'settings\games_password.lock')) { 'SET' } else { 'NOT_SET' }) }
                catch { $script:gamesLock = 'UNKNOWN' }
                if ($err -eq '') { $script:lastOk = Get-Date }
            }
        }
    }
    catch { $err = $_.Exception.Message }

    if ($err -ne $script:lastErr) {      # the log only records a change, not the same message every few seconds
        if ($err -ne '') { Write-Log ("Problem: " + $err) } else { Write-Log 'OK again.' }
        $script:lastErr = $err
    }
    if ($copied -gt 0) { Write-Log ("Updated {0} file(s) in the cache." -f $copied) }
    Save-Status $server $false $start $reachable $err $copied

    # keep the heartbeat fresh while waiting for the next round: the Dashboard uses it to show Running / Not running
    for ($t = 0; $t -lt $Interval; $t++) { Start-Sleep -Seconds 1; Beat }
}
