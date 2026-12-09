# Check_Average.ps1 - READ ONLY. Finds why AVERAGE is blank (improvement #9: no graph).
# Same rule as BMWW: AVERAGE = cells L18, L19, L20 of the lot DATA file.
# Writes only inside Check_Average_result (next to this script): report.txt + up to 3 sample CSV.
param([string]$Folder)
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

$rows = @((Get-Content -LiteralPath $json.FullName -Raw -Encoding UTF8 | ConvertFrom-Json).Rows)
$done = @($rows | Where-Object { $_.Status -eq 'DONE' })
$with = @($done | Where-Object { $null -ne $_.Average })
$report.Add("File       : $($json.FullName)")
$report.Add("Lots       : $($rows.Count)   DONE: $($done.Count)   DONE with AVERAGE: $($with.Count)")

$samples = 0
foreach ($r in ($done | Where-Object { $null -eq $_.Average } | Sort-Object { [datetime]$_.Start } -Descending | Select-Object -First 10)) {
    $report.Add('')
    $report.Add("LOT $($r.Barcode)  start $($r.Start)  tries $($r.AverageTries)")
    $p = [string]$r.DataPath
    $report.Add("  DataPath : $p")
    if (-not $p -or -not (Test-Path -LiteralPath $p)) { $report.Add('  RESULT   : DATA file not found (moved, deleted, or this is not the machine PC)'); continue }
    if (Test-Path -LiteralPath $p -PathType Container) { $report.Add('  RESULT   : DataPath is a folder with no data CSV'); continue }
    try {
        $lines = @(Get-Content -LiteralPath $p)
        $report.Add("  Lines    : $($lines.Count)")
        $numbers = 0
        foreach ($n in 18..20) {
            $cell = ''
            if ($n -le $lines.Count) {
                $cells = [regex]::Split($lines[$n - 1], ',(?=(?:[^"]*"[^"]*")*[^"]*$)')
                if ($cells.Count -ge 12) { $cell = $cells[11].Trim().Trim('"').Trim() }
            }
            $value = 0.0
            if ([double]::TryParse($cell, [Globalization.NumberStyles]::Float, [Globalization.CultureInfo]::InvariantCulture, [ref]$value)) { $numbers++ }
            $report.Add("  L$n      : '$cell'")
        }
        if ($numbers -eq 0) { $report.Add('  RESULT   : no number in L18-L20 (file layout is different)') }
        else { $report.Add("  RESULT   : $numbers number(s) found, so BMWW should have an AVERAGE (check that BMWW is the latest build and running)") }
        if ($samples -lt 3) { Copy-Item -LiteralPath $p -Destination $out -Force; $samples++ }
    }
    catch { $report.Add("  RESULT   : cannot read file - $($_.Exception.Message)") }
}

$report | Set-Content -LiteralPath (Join-Path $out 'report.txt') -Encoding UTF8
$report | ForEach-Object { Write-Host $_ }
Write-Host ''
Write-Host "Saved to: $out"
