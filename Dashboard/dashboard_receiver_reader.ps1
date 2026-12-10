param([string]$Action = 'status')
$data = Join-Path $env:APPDATA 'Dashboard'
$cfg  = Join-Path $data 'receiver_paths.txt'
$stop = Join-Path $data 'receiver_reader.stop'
$vbs  = Join-Path ([Environment]::GetFolderPath('Startup')) 'BMWW Dashboard Receiver Reader.vbs'
$cmd  = "powershell -NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File ""$PSCommandPath"" run"
New-Item -ItemType Directory -Force $data | Out-Null

function Start-Reader { Remove-Item $stop -ErrorAction SilentlyContinue; Start-Process powershell -WindowStyle Hidden -ArgumentList "-NoProfile -ExecutionPolicy Bypass -File `"$PSCommandPath`" run" }
function Test-Running { $m = $null; if ([Threading.Mutex]::TryOpenExisting('BMWWReceiverReader', [ref]$m)) { $m.Dispose(); return $true }; $false }

switch ($Action) {
  'install'   { Set-Content $vbs ('CreateObject("WScript.Shell").Run "' + $cmd.Replace('"','""') + '", 0, False') -Encoding Unicode; Start-Reader; 'Installed and started.' }
  'uninstall' { Remove-Item $vbs -ErrorAction SilentlyContinue; Set-Content $stop 1; 'Uninstalled.' }
  'start'     { Start-Reader; 'Started.' }
  'stop'      { Set-Content $stop 1; 'Stopping.' }
  'status'    { "Running: $(Test-Running)"; "Installed: $(Test-Path $vbs)"; if (Test-Path $cfg) { Get-Content $cfg } else { 'Paths not set. Save them in Dashboard Settings.' } }
  'run' {
    $new = $false
    $mutex = New-Object Threading.Mutex($true, 'BMWWReceiverReader', [ref]$new)
    if (-not $new) { return }
    while ((Test-Path $data) -and -not (Test-Path $stop)) {
      $p = @(Get-Content $cfg -ErrorAction SilentlyContinue)
      if ($p.Count -ge 2 -and $p[0] -and $p[1] -and (Test-Path -LiteralPath $p[0]) -and (Test-Path -LiteralPath $p[1])) {
        $src = (Get-Item -LiteralPath $p[1]).FullName.TrimEnd('\')
        $dst = Join-Path $p[0] 'received'
        # Iwas paikot-ikot kapag nasa loob ng Receiver path ang Saving path
        foreach ($f in Get-ChildItem -LiteralPath $src -Recurse -File -ErrorAction SilentlyContinue | Where-Object { -not $_.FullName.StartsWith($dst, 'OrdinalIgnoreCase') -and $_.Name -notlike '~$*' -and $_.Extension -ne '.tmp' }) {
          $t = Join-Path $dst $f.FullName.Substring($src.Length + 1)
          $old = Get-Item -LiteralPath $t -ErrorAction SilentlyContinue
          if ($old -and $old.Length -eq $f.Length -and $old.LastWriteTimeUtc -ge $f.LastWriteTimeUtc) { continue }
          try { New-Item -ItemType Directory -Force (Split-Path $t) | Out-Null; Copy-Item -LiteralPath $f.FullName -Destination $t -Force -ErrorAction Stop }
          catch { Add-Content (Join-Path $data 'receiver_reader.log') "$(Get-Date -f s) $($f.FullName): $($_.Exception.Message)" }
        }
      }
      Start-Sleep -Seconds 5
    }
    $mutex.ReleaseMutex()
  }
}
