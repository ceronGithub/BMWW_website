# Check_Average.ps1 - Finds why AVERAGE is blank (improvement #9: no graph) and fixes what can be fixed.
# Same rule as BMWW: AVERAGE = row "Average", column "Mww" of the [Summary] table of the lot DATA file (the real average of the rowbar).
# DIAGNOSE (always) is READ ONLY. It writes only inside Check_Average_result (next to this script): report.txt + up to 3 sample CSV.
# FIX (only if you answer Y, or run with -Fix; never with -NoFix): for a DONE lot with no AVERAGE whose DATA file already has
#   a number in Summary > Average > Mww, it clears AverageTries / AverageFileTime in lot_tracking.json so BMWW reads the AVERAGE again.
#   A backup of lot_tracking.json is saved in Check_Average_result first. It never writes an AVERAGE itself and never touches a DATA file.
#   BMWW must be closed for the fix (a running BMWW would write its own copy over it).
param([string]$Folder, [switch]$Fix, [switch]$NoFix)
$ErrorActionPreference = 'Stop'

if (-not $Folder) { $Folder = Read-Host 'Paste the Saving path of BMWW (run this on the machine PC)' }
$Folder = $Folder.Trim().Trim('"')
if (-not $Folder -or -not (Test-Path -LiteralPath $Folder)) { Write-Host "Folder not found: $Folder"; exit 1 }

$json = Get-ChildItem -LiteralPath $Folder -Recurse -Filter 'lot_tracking.json' -File -ErrorAction SilentlyContinue |
    Sort-Object LastWriteTime -Descending | Select-Object -First 1
if (-not $json) { Write-Host "lot_tracking.json not found under $Folder"; exit 1 }

$out = Join-Path $PSScriptRoot 'Check_Average_result'
New-Item -ItemType Directory -Force -Path $out | Out-Null
$report = New-Object System.Collections.Generic.List[string]

# Kind: MISSING | FOLDER | NUMBERS | NONUMBER | UNREADABLE
function Split-CsvLine([string]$line) {
    return [regex]::Split($line, ',(?=(?:[^"]*"[^"]*")*[^"]*$)')
}
function Get-DataState([string]$p) {
    $s = @{ Kind = ''; Lines = 0; Numbers = 0; Cells = @(); Error = '' }
    if (-not $p -or -not (Test-Path -LiteralPath $p)) { $s.Kind = 'MISSING'; return $s }
    if (Test-Path -LiteralPath $p -PathType Container) { $s.Kind = 'FOLDER'; return $s }
    try {
        $lines = @(Get-Content -LiteralPath $p)
        $s.Lines = $lines.Count
        $value = 0.0
        # [Summary] -> next line is the header (",WRR,Mww,PT,...") -> the row that starts with "Average"; value is in the Mww column
        for ($i = 0; $i -lt $lines.Count - 1; $i++) {
            if (-not $lines[$i].Trim().StartsWith('[Summary]', [StringComparison]::OrdinalIgnoreCase)) { continue }
            $head = Split-CsvLine $lines[$i + 1]
            $col = -1
            for ($c = 0; $c -lt $head.Count; $c++) { if ($head[$c].Trim().Trim('"').Trim() -ieq 'Mww') { $col = $c; break } }
            if ($col -ge 0) {
                for ($j = $i + 2; $j -lt $lines.Count; $j++) {
                    $cells = Split-CsvLine $lines[$j]
                    $first = $cells[0].Trim().Trim('"').Trim()
                    if ($first -ieq 'Average') {
                        $cell = ''
                        if ($col -lt $cells.Count) { $cell = $cells[$col].Trim().Trim('"').Trim() }
                        if ([double]::TryParse($cell, [Globalization.NumberStyles]::Float, [Globalization.CultureInfo]::InvariantCulture, [ref]$value)) { $s.Numbers++ }
                        $s.Cells += $cell
                        break
                    }
                    if ($first -like 'Start time*') { break }
                }
            }
            break
        }
        if ($s.Numbers -gt 0) { $s.Kind = 'NUMBERS' } else { $s.Kind = 'NONUMBER' }
    }
    catch { $s.Kind = 'UNREADABLE'; $s.Error = $_.Exception.Message }
    return $s
}

$rows = @((Get-Content -LiteralPath $json.FullName -Raw -Encoding UTF8 | ConvertFrom-Json).Rows)
$done = @($rows | Where-Object { $_.Status -eq 'DONE' })
$with = @($done | Where-Object { $null -ne $_.Average })
$report.Add("File       : $($json.FullName)")
$report.Add("Lots       : $($rows.Count)   DONE: $($done.Count)   DONE with AVERAGE: $($with.Count)")

$blank = @()
for ($i = 0; $i -lt $rows.Count; $i++) {
    if ($rows[$i].Status -eq 'DONE' -and $null -eq $rows[$i].Average) { $blank += [pscustomobject]@{ Index = $i; Row = $rows[$i] } }
}
$blankAll = $blank.Count
$blank = @($blank | Sort-Object { [datetime]$_.Row.Start } -Descending | Select-Object -First 30)

$results = New-Object System.Collections.Generic.List[object]
$samples = 0
foreach ($b in $blank) {
    $r = $b.Row
    $report.Add('')
    $report.Add("LOT $($r.Barcode)  start $($r.Start)  tries $($r.AverageTries)")
    $p = [string]$r.DataPath
    $report.Add("  DataPath : $p")
    $st = Get-DataState $p
    switch ($st.Kind) {
        'MISSING'    { $report.Add('  RESULT   : DATA file not found (moved, deleted, or this is not the machine PC)') }
        'FOLDER'     { $report.Add('  RESULT   : DataPath is a folder with no data CSV') }
        'UNREADABLE' { $report.Add("  RESULT   : cannot read file - $($st.Error)") }
        default {
            $report.Add("  Lines    : $($st.Lines)")
            foreach ($c in $st.Cells) { $report.Add("  Summary Average / Mww : '$c'") }
            if ($st.Kind -eq 'NONUMBER') {
                $report.Add('  RESULT   : no Average under Mww in the [Summary] table (the measurement did not finish, the file was cut, or the layout is different)')
                $report.Add("  NOTE     : the file has $($st.Lines) line(s)")
            }
            else { $report.Add("  RESULT   : $($st.Numbers) number(s) found, so BMWW can read an AVERAGE") }
            if ($samples -lt 3) { Copy-Item -LiteralPath $p -Destination $out -Force; $samples++ }
        }
    }
    if ($st.Kind -eq 'NUMBERS') { $report.Add('  FIX      : can be fixed (BMWW will read the AVERAGE again)') }
    else { $report.Add('  FIX      : cannot be fixed here: there is no usable data to average (an AVERAGE is never made up)') }
    $results.Add([pscustomobject]@{ Index = $b.Index; Barcode = $r.Barcode; Kind = $st.Kind })
}
if ($blankAll -gt $blank.Count) { $report.Add(''); $report.Add("(only the latest $($blank.Count) of $blankAll DONE lots without AVERAGE are checked)") }

$fixable = @($results | Where-Object { $_.Kind -eq 'NUMBERS' })
$cannot  = @($results | Where-Object { $_.Kind -ne 'NUMBERS' })
$report.Add('')
$report.Add("SUMMARY    : $($fixable.Count) lot(s) can be fixed, $($cannot.Count) lot(s) cannot (no DATA file, empty file or different layout)")

$report | ForEach-Object { Write-Host $_ }
$report | Set-Content -LiteralPath (Join-Path $out 'report.txt') -Encoding UTF8
$logStart = $report.Count

$isServerCopy = $json.FullName -match '[\\/]sender[\\/]'
if ($fixable.Count -gt 0 -and -not $NoFix -and $isServerCopy) {
    $report.Add('FIX RESULT: not done: this is the Server copy of lot_tracking.json (the sender folder). BMWW on the machine PC would write over it. Run this again and paste the Saving path of BMWW on the machine PC.')
}
elseif ($fixable.Count -gt 0 -and -not $NoFix) {
    Write-Host ''
    $go = $Fix.IsPresent
    if (-not $go) {
        $a = Read-Host "Fix $($fixable.Count) lot(s) now? A backup of lot_tracking.json is saved first. BMWW must be closed [Y/N]"
        $go = ($a -match '^\s*[Yy]')
    }
    if ($go) {
        $tmp = $null
        try {
            if (@(Get-Process -Name 'BMWW' -ErrorAction SilentlyContinue).Count -gt 0) {
                $report.Add('FIX RESULT: not done: BMWW is running. Close BMWW, then run this again.')
            }
            else {
                $targets = @{}
                foreach ($f in $fixable) { $targets[[int]$f.Index] = $true }

                $enc = [Text.Encoding]::UTF8
                $raw = [IO.File]::ReadAllText($json.FullName, $enc)
                $lines = [regex]::Split($raw, '(?<=\n)')      # keeps every line ending as it is
                $inRows = $false; $inRow = $false; $rowIdx = -1
                $changedRows = @{}
                for ($n = 0; $n -lt $lines.Count; $n++) {
                    $t = $lines[$n].Trim()
                    if (-not $inRows) { if ($t -match '^"Rows"\s*:\s*\[$') { $inRows = $true }; continue }
                    if (-not $inRow) {
                        if ($t -eq '{') { $inRow = $true; $rowIdx++ }
                        elseif ($t -match '^\]') { $inRows = $false }
                        continue
                    }
                    if ($t -match '^\},?$') { $inRow = $false; continue }
                    if ($targets.ContainsKey($rowIdx)) {
                        $new = [regex]::Replace($lines[$n], '^(\s*"AverageTries"\s*:\s*)-?\d+', '${1}0')
                        $new = [regex]::Replace($new, '^(\s*"AverageFileTime"\s*:\s*)(null|"[^"]*")', '${1}null')
                        if ($new -ne $lines[$n]) { $lines[$n] = $new; $changedRows[$rowIdx] = $true }
                    }
                }
                if ($rowIdx + 1 -ne $rows.Count) { throw "unexpected lot_tracking.json layout (found $($rowIdx + 1) lots, expected $($rows.Count)); nothing was changed" }

                if ($changedRows.Count -eq 0) {
                    $report.Add('FIX RESULT: nothing to change in lot_tracking.json: BMWW is already set to read these lots again. Open BMWW (the latest build); if the AVERAGE stays blank, BMWW is not the latest build.')
                }
                else {
                    $bak = Join-Path $out ('lot_tracking.json.bak_' + (Get-Date -Format 'yyyyMMdd_HHmmss'))
                    Copy-Item -LiteralPath $json.FullName -Destination $bak -Force
                    $tmp = $json.FullName + '.tmp_fix'
                    [IO.File]::WriteAllText($tmp, ($lines -join ''), (New-Object System.Text.UTF8Encoding($false)))

                    # check the new file before it replaces the old one
                    $chk = @((Get-Content -LiteralPath $tmp -Raw -Encoding UTF8 | ConvertFrom-Json).Rows)
                    if ($chk.Count -ne $rows.Count) { throw 'the new file has a different number of lots; nothing was changed' }
                    foreach ($ix in $changedRows.Keys) {
                        if ($chk[$ix].Barcode -ne $rows[$ix].Barcode -or $chk[$ix].AverageTries -ne 0 -or $null -ne $chk[$ix].AverageFileTime) { throw 'the new file did not pass the check; nothing was changed' }
                    }
                    Move-Item -LiteralPath $tmp -Destination $json.FullName -Force
                    $tmp = $null
                    $report.Add("FIX RESULT: done for $($changedRows.Count) lot(s). Backup: $bak")
                    $report.Add('NEXT      : open BMWW. It reads the AVERAGE again; the Dashboard shows it after the next sync to the Server path.')
                }
            }
        }
        catch { $report.Add("FIX RESULT: failed - $($_.Exception.Message). lot_tracking.json was not replaced.") }
        finally { if ($tmp -and (Test-Path -LiteralPath $tmp)) { Remove-Item -LiteralPath $tmp -Force -ErrorAction SilentlyContinue } }
    }
    else { $report.Add('FIX RESULT: not done (you answered N).') }
}
elseif ($fixable.Count -eq 0 -and $results.Count -gt 0) {
    $report.Add('FIX RESULT: nothing to fix here. The DATA files of these lots have no numbers to average (or there is no DATA file). Check the machine: the measurement must finish and write the DATA file.')
}

for ($k = $logStart; $k -lt $report.Count; $k++) { Write-Host $report[$k] }
$report | Set-Content -LiteralPath (Join-Path $out 'report.txt') -Encoding UTF8
Write-Host ''
Write-Host "Saved to: $out"
