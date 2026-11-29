@echo off
REM ======================================================================
REM FILE   : master-analyze.bat
REM ANO    : Binabasa ang mga master CSV sa Data source 1 at kinukuwenta
REM          ang Master Correl (R Square, slope, intercept, status, diff
REM          kada slider). Isang takbo kada pindot ng button (hindi
REM          tuloy-tuloy). Basa lang ang Data source (Rule 7).
REM          Pinapatakbo ito ng macro (nakatago); huwag buksan nang mano-mano.
REM INPUT  : master-analyze.request.txt sa tabi ng bat (gawa ng macro).
REM          Mga linya key=value: mode (correl), ds1, saving, machine,
REM          today (yyyy-mm-dd), timeout (segundo), at mga constant
REM          (max_files, csv_max_bytes, header_count, header_scan,
REM          header_row, barcode_row, data_row, date_col, actual_col,
REM          master_col, actual_avg_col, master_avg_col, slider_count,
REM          pass_min, fail_below, green_max, yellow_max, round_digits).
REM          Ang mga column ay 0-based (F = 5, DA = 104); ang mga row ay
REM          1-based (header 2, barcode 4, data 5).
REM OUTPUT : <saving>\master\results\correl_latest.txt (key=value, tapos
REM          #TABLE at isang linya kada slider, hiwalay ng |).
REM          Kapag error: error=<code> (at error_detail kung barcodeCheck).
REM          Isinusulat muna sa .tmp, tapos nire-rename.
REM STOP   : gumawa ng master-analyze.cancel sa tabi ng bat (error=cancelled).
REM NOTE   : Isang takbo lang sa isang pagkakataon (master-analyze.lock).
REM          Ang PowerShell code ay nasa ilalim ng file na ito, sa mga linyang
REM          may PS na prefix (hindi iyon binabasa ng cmd).
REM VERSION: v1 | 2026-11-29 | Unang version (macro task M1: correl lang)
REM ======================================================================
setlocal EnableExtensions DisableDelayedExpansion
set "baseDir=%~dp0"
set "msSelf=%~f0"
set "msRequest=%baseDir%master-analyze.request.txt"
set "msCancel=%baseDir%master-analyze.cancel"
set "lockFile=%baseDir%master-analyze.lock"
set "mainRan="
2>nul (9>>"%lockFile%" call :main)
if not defined mainRan echo May tumatakbo nang master-analyze.bat. Hindi nagsimula ang pangalawa.
endlocal
exit /b 0

:main
set "mainRan=1"
if not exist "%msRequest%" exit /b 0
powershell -NoProfile -ExecutionPolicy Bypass -Command "$c = Get-Content -LiteralPath $env:msSelf | Where-Object { $_.StartsWith('::PS ') } | ForEach-Object { $_.Substring(5) }; Invoke-Expression ($c -join [Environment]::NewLine)" >nul 2>&1
exit /b 0

REM ---------------- PowerShell code (huwag galawin ang prefix) ----------------
::PS $ErrorActionPreference = 'Stop'
::PS $ci = [Globalization.CultureInfo]::InvariantCulture
::PS $fmt = 'yyyy-MM-dd HH:mm:ss'
::PS $req = @{}
::PS foreach ($l in [IO.File]::ReadAllLines($env:msRequest, [Text.Encoding]::Default)) { $i = $l.IndexOf('='); if ($i -gt 0) { $req[$l.Substring(0, $i)] = $l.Substring($i + 1) } }
::PS function Num([string]$k) { return [double]::Parse($req[$k], $ci) }
::PS $resultDir = Join-Path $req['saving'] 'master\results'
::PS $resultFile = Join-Path $resultDir 'correl_latest.txt'
::PS $resultTmp = Join-Path $resultDir 'correl_latest.tmp'
::PS function Save-Lines($lines) {
::PS   if (-not (Test-Path -LiteralPath $resultDir)) { [void](New-Item -ItemType Directory -Path $resultDir -Force) }
::PS   [IO.File]::WriteAllLines($resultTmp, [string[]]$lines, [Text.Encoding]::Default)
::PS   for ($n = 0; $n -lt 30; $n++) { try { Move-Item -LiteralPath $resultTmp -Destination $resultFile -Force -ErrorAction Stop; break } catch { Start-Sleep -Milliseconds 100 } }
::PS }
::PS function Fail([string]$code, [string]$detail) {
::PS   $out = @('schema_version=1', ('error=' + $code))
::PS   if ($detail) { $out += ('error_detail=' + $detail.Replace("`r", ' ').Replace("`n", ' ')) }
::PS   Save-Lines $out
::PS   exit 0
::PS }
::PS function Split-Csv([string]$s) {
::PS   $o = New-Object 'System.Collections.Generic.List[string]'
::PS   $sb = New-Object Text.StringBuilder
::PS   $q = $false
::PS   for ($i = 0; $i -lt $s.Length; $i++) {
::PS     $c = $s[$i]
::PS     if ($q) {
::PS       if ($c -eq '"') { if ($i + 1 -lt $s.Length -and $s[$i + 1] -eq '"') { [void]$sb.Append('"'); $i++ } else { $q = $false } } else { [void]$sb.Append($c) }
::PS     } else {
::PS       if ($c -eq '"') { $q = $true } elseif ($c -eq ',') { $o.Add($sb.ToString()); [void]$sb.Clear() } else { [void]$sb.Append($c) }
::PS     }
::PS   }
::PS   $o.Add($sb.ToString())
::PS   return ,$o
::PS }
::PS function Get-Cell($cells, [int]$idx) { if ($idx -lt $cells.Count) { return $cells[$idx].Trim() } else { return '' } }
::PS function To-Num([string]$t) { $v = 0.0; if ([double]::TryParse($t, [Globalization.NumberStyles]::Float, $ci, [ref]$v)) { return $v } else { return $null } }
::PS function Parse-Date([string]$t) {
::PS   $m = [regex]::Match($t.Trim(), '^(\d{1,4})[/-](\d{1,2})[/-](\d{1,4})(?:[ T,]+(\d{1,2}):(\d{2})(?::(\d{2}))?\s*([AaPp][Mm])?)?$')
::PS   if (-not $m.Success) { return $null }
::PS   $a = [int]$m.Groups[1].Value; $b = [int]$m.Groups[2].Value; $c = [int]$m.Groups[3].Value
::PS   if ($m.Groups[1].Value.Length -eq 4) { $y = $a; $mo = $b; $d = $c } else { $y = $c; if ($y -lt 100) { $y += 2000 }; if ($a -gt 12) { $d = $a; $mo = $b } else { $mo = $a; $d = $b } }
::PS   $h = 0; $mi = 0; $s = 0
::PS   if ($m.Groups[4].Success) { $h = [int]$m.Groups[4].Value }
::PS   if ($m.Groups[5].Success) { $mi = [int]$m.Groups[5].Value }
::PS   if ($m.Groups[6].Success) { $s = [int]$m.Groups[6].Value }
::PS   if ($m.Groups[7].Success) { $pm = ($m.Groups[7].Value.ToLower() -eq 'pm'); if ($pm -and $h -lt 12) { $h += 12 }; if ((-not $pm) -and $h -eq 12) { $h = 0 } }
::PS   try { return [datetime]::new($y, $mo, $d, $h, $mi, $s) } catch { return $null }
::PS }
::PS function Check-Barcodes($list) {
::PS   $bad = @()
::PS   $slots = @(); $filled = @()
::PS   for ($i = 0; $i -lt $list.Count; $i++) { if ($list[$i] -eq '') { $slots += ($i + 1) } else { $filled += $list[$i] } }
::PS   if ($filled.Count -ne [int]$req['slider_count']) { $bad += ([string]$filled.Count + ' ang nabasang barcode, dapat ' + $req['slider_count']) }
::PS   if ($slots.Count -gt 0) { $bad += ('may ' + $slots.Count + ' blangkong barcode (slot ' + (($slots | Select-Object -First 5) -join ', ') + $(if ($slots.Count -gt 5) { ' at iba pa' } else { '' }) + ')') }
::PS   $seen = @{}; $dups = @()
::PS   foreach ($f in $filled) { $k = $f.ToLower(); if ($seen.ContainsKey($k)) { if ($dups -notcontains $f) { $dups += $f } } else { $seen[$k] = 1 } }
::PS   if ($dups.Count -gt 0) { $bad += ('may dobleng barcode: ' + (($dups | Select-Object -First 5) -join ', ') + $(if ($dups.Count -gt 5) { ' at iba pa' } else { '' })) }
::PS   $fmts = @($filled | Where-Object { $_ -notmatch '^[^\s,;"''<>]+$' })
::PS   if ($fmts.Count -gt 0) { $bad += ('may barcode na mali ang anyo: ' + (($fmts | Select-Object -First 5) -join ', ') + $(if ($fmts.Count -gt 5) { ' at iba pa' } else { '' })) }
::PS   return $bad
::PS }
::PS try {
::PS   $sw = [Diagnostics.Stopwatch]::StartNew()
::PS   $tmo = [int](Num 'timeout')
::PS   $ds1 = $req['ds1']
::PS   if (-not $ds1) { Fail 'noSource' '' }
::PS   if (-not (Test-Path -LiteralPath $ds1 -PathType Container)) { Fail 'notConnected' '' }
::PS   $sliders = [int]$req['slider_count']
::PS   $dayStart = [datetime]::ParseExact($req['today'], 'yyyy-MM-dd', $ci)
::PS   $dayEnd = $dayStart.AddDays(1)
::PS   $maxBytes = [long]$req['csv_max_bytes']
::PS   $files = @(Get-ChildItem -LiteralPath $ds1 -File -Filter '*.csv' -ErrorAction SilentlyContinue | Sort-Object LastWriteTime -Descending)
::PS   if ($files.Count -eq 0) { Fail 'emptyFolder' '' }
::PS   $files = @($files | Select-Object -First ([int]$req['max_files']))
::PS   $hasMaster = $false; $unreadable = 0; $checked = 0
::PS   foreach ($f in $files) {
::PS     if (Test-Path -LiteralPath $env:msCancel) { Fail 'cancelled' '' }
::PS     if ($sw.Elapsed.TotalSeconds -gt $tmo) { Fail 'timeout' '' }
::PS     $checked++
::PS     if ($f.Length -gt $maxBytes) { $unreadable++; continue }
::PS     $lines = New-Object 'System.Collections.Generic.List[string]'
::PS     try {
::PS       $fs = New-Object IO.FileStream($f.FullName, [IO.FileMode]::Open, [IO.FileAccess]::Read, [IO.FileShare]::ReadWrite)
::PS       $sr = New-Object IO.StreamReader($fs, [Text.Encoding]::Default)
::PS       while (-not $sr.EndOfStream) { $lines.Add($sr.ReadLine()) }
::PS       $sr.Close(); $fs.Close()
::PS     } catch { $unreadable++; continue }
::PS     if ($lines.Count -lt [int]$req['barcode_row']) { continue }
::PS     $iHead = [int]$req['header_row'] - 1
::PS     $iBar = [int]$req['barcode_row'] - 1
::PS     $iData = [int]$req['data_row'] - 1
::PS     $head = Split-Csv $lines[$iHead]
::PS     $hc = 0
::PS     for ($i = 0; $i -lt [Math]::Min($head.Count, [int]$req['header_scan']); $i++) { if ($head[$i].Trim() -ne '') { $hc++ } }
::PS     if ($hc -ne [int]$req['header_count']) { continue }
::PS     $hasMaster = $true
::PS     $bestIdx = -1; $bestDate = $null
::PS     $dateCol = [int]$req['date_col']
::PS     for ($r = $iData; $r -lt $lines.Count; $r++) {
::PS       $ln = $lines[$r]
::PS       if ($ln.Length -eq 0) { continue }
::PS       if ($ln.IndexOf('"') -ge 0) { $cells = Split-Csv $ln; $dt = Get-Cell $cells $dateCol } else { $p = $ln.Split(',', $dateCol + 2); if ($p.Count -le $dateCol) { continue }; $dt = $p[$dateCol].Trim() }
::PS       $d = Parse-Date $dt
::PS       if ($d -and $d -ge $dayStart -and $d -lt $dayEnd -and ((-not $bestDate) -or $d -gt $bestDate)) { $bestDate = $d; $bestIdx = $r }
::PS     }
::PS     if ($bestIdx -lt 0) { continue }
::PS     $bc = Split-Csv $lines[$iBar]
::PS     $bcList = @(); for ($k = 0; $k -lt $sliders; $k++) { $bcList += (Get-Cell $bc ([int]$req['actual_col'] + $k)) }
::PS     $bad = Check-Barcodes $bcList
::PS     if ($bad.Count -gt 0) { Fail 'barcodeCheck' ('Hindi tinuloy ang pagbasa ng ' + $f.Name + ': ' + ($bad -join '; ') + '. Suriin ang file para maiwasan ang maling basa ng data.') }
::PS     $row = Split-Csv $lines[$bestIdx]
::PS     $act = @(); $mas = @()
::PS     for ($k = 0; $k -lt $sliders; $k++) { $act += , (To-Num (Get-Cell $row ([int]$req['actual_col'] + $k))); $mas += , (To-Num (Get-Cell $row ([int]$req['master_col'] + $k))) }
::PS     $n = 0; $sx = 0.0; $sy = 0.0
::PS     for ($k = 0; $k -lt $sliders; $k++) { if ($act[$k] -ne $null -and $mas[$k] -ne $null) { $n++; $sx += $mas[$k]; $sy += $act[$k] } }
::PS     if ($n -lt 2) { Fail 'noRegression' '' }
::PS     $mx = $sx / $n; $my = $sy / $n; $sxx = 0.0; $syy = 0.0; $sxy = 0.0
::PS     for ($k = 0; $k -lt $sliders; $k++) { if ($act[$k] -ne $null -and $mas[$k] -ne $null) { $dx = $mas[$k] - $mx; $dy = $act[$k] - $my; $sxx += $dx * $dx; $syy += $dy * $dy; $sxy += $dx * $dy } }
::PS     if ($sxx -eq 0 -or $syy -eq 0) { Fail 'noRegression' '' }
::PS     $slope = $sxy / $sxx; $icpt = $my - $slope * $mx; $rsq = ($sxy * $sxy) / ($sxx * $syy)
::PS     $status = 'WARNING'
::PS     if ($rsq -ge (Num 'pass_min')) { $status = 'PASS' } elseif ($rsq -lt (Num 'fail_below')) { $status = 'FAIL' }
::PS     $aa = To-Num (Get-Cell $row ([int]$req['actual_avg_col'])); $ma = To-Num (Get-Cell $row ([int]$req['master_avg_col']))
::PS     if ($aa -eq $null) { $t = 0.0; $c = 0; foreach ($v in $act) { if ($v -ne $null) { $t += $v; $c++ } }; if ($c -gt 0) { $aa = $t / $c } }
::PS     if ($ma -eq $null) { $t = 0.0; $c = 0; foreach ($v in $mas) { if ($v -ne $null) { $t += $v; $c++ } }; if ($c -gt 0) { $ma = $t / $c } }
::PS     $out = New-Object 'System.Collections.Generic.List[string]'
::PS     $table = New-Object 'System.Collections.Generic.List[string]'
::PS     $worstB = ''; $worstD = -1.0
::PS     $digits = [int]$req['round_digits']
::PS     for ($k = 0; $k -lt $sliders; $k++) {
::PS       $sa = ''; $sm = ''; $sd = ''; $lv = ''
::PS       if ($act[$k] -ne $null) { $sa = $act[$k].ToString('R', $ci) }
::PS       if ($mas[$k] -ne $null) { $sm = $mas[$k].ToString('R', $ci) }
::PS       if ($act[$k] -ne $null -and $mas[$k] -ne $null) {
::PS         $df = [Math]::Round([Math]::Abs($act[$k] - $mas[$k]), $digits)
::PS         $sd = $df.ToString('R', $ci)
::PS         if ($df -le (Num 'green_max')) { $lv = 'green' } elseif ($df -le (Num 'yellow_max')) { $lv = 'yellow' } else { $lv = 'red' }
::PS         if ($df -gt $worstD) { $worstD = $df; $worstB = $bcList[$k] }
::PS       }
::PS       $table.Add(([string]($k + 1)) + '|' + $bcList[$k] + '|' + $sa + '|' + $sm + '|' + $sd + '|' + $lv)
::PS     }
::PS     $out.Add('schema_version=1')
::PS     $out.Add('machine=' + $req['machine'])
::PS     $out.Add('run_time=' + (Get-Date).ToString($fmt, $ci))
::PS     $out.Add('status=' + $status)
::PS     $out.Add('r_squared=' + $rsq.ToString('R', $ci))
::PS     $out.Add('slope=' + $slope.ToString('R', $ci))
::PS     $out.Add('intercept=' + $icpt.ToString('R', $ci))
::PS     $out.Add('record_time=' + $bestDate.ToString($fmt, $ci))
::PS     $out.Add('file_name=' + $f.Name)
::PS     $out.Add('actual_avg=' + $(if ($aa -ne $null) { $aa.ToString('R', $ci) } else { '' }))
::PS     $out.Add('master_avg=' + $(if ($ma -ne $null) { $ma.ToString('R', $ci) } else { '' }))
::PS     $out.Add('checked_files=' + $checked)
::PS     $out.Add('unreadable_files=' + $unreadable)
::PS     $out.Add('worst_barcode=' + $worstB)
::PS     $out.Add('worst_diff=' + $(if ($worstD -ge 0) { $worstD.ToString('R', $ci) } else { '' }))
::PS     $out.Add('#TABLE')
::PS     foreach ($t in $table) { $out.Add($t) }
::PS     Save-Lines $out
::PS     exit 0
::PS   }
::PS   if ($hasMaster) { Fail 'noRecordToday' '' } else { Fail 'noMasterFile' '' }
::PS } catch {
::PS   Fail 'batError' $_.Exception.Message
::PS }
