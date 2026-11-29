@echo off
REM ======================================================================
REM FILE   : master-sync.bat
REM ANO    : Pagkatapos ng Master Correl, ipinapadala sa Server path ang
REM          status (<server>\master\status\<machine>_correl.status) at
REM          kinokopya ang pinakabagong Excel ng Correl bilang
REM          <server>\master-correl\<machine>\<petsa>\master-correl_latest.xlsx
REM          (overwrite lang). Kapag Not connected ang Server, uulit-ulitin
REM          kada retry_seconds hanggang retry_minutes, tapos susuko.
REM          Pinapatakbo ng macro (nakatago); huwag buksan nang mano-mano.
REM INPUT  : master-sync.request.txt sa tabi ng bat. Mga key: run_id,
REM          server, saving, machine, wait_xlsx_seconds, retry_seconds,
REM          retry_minutes. Binabasa ang <saving>\master\results\correl_latest.txt
REM          at ang pinakabagong master-correl_*.xlsx sa <saving>\master-correl.
REM OUTPUT : master-sync.result sa tabi ng bat: run_id, state (sending,
REM          pending, ok, failed), time, detail (noMachine, noCorrelFile,
REM          correlError, notConnected, error, timeout, batError).
REM          Ang bagong takbo (ibang run_id sa request) ang papalit sa lumang
REM          takbo; titigil ang luma nang walang sinusulat.
REM NOTE   : Basa lang sa Saving path (Rule 7); ang Server lang ang sinusulatan.
REM          Isinusulat muna sa .tmp, tapos nire-rename. Ang PowerShell code
REM          ay nasa ilalim ng file na ito (mga linyang may PS na prefix).
REM          Hindi ginalaw ang server-sync.bat.
REM VERSION: v1 | 2026-11-30 | Unang version (macro task M4)
REM ======================================================================
setlocal EnableExtensions DisableDelayedExpansion
set "baseDir=%~dp0"
set "msSelf=%~f0"
set "msyncRequest=%baseDir%master-sync.request.txt"
set "msyncResult=%baseDir%master-sync.result"
if not exist "%msyncRequest%" exit /b 0
powershell -NoProfile -ExecutionPolicy Bypass -Command "$c = Get-Content -LiteralPath $env:msSelf | Where-Object { $_.StartsWith('::PS ') } | ForEach-Object { $_.Substring(5) }; Invoke-Expression ($c -join [Environment]::NewLine)" >nul 2>&1
endlocal
exit /b 0

REM ---------------- PowerShell code (huwag galawin ang prefix) ----------------
::PS $ErrorActionPreference = 'Stop'
::PS $ci = [Globalization.CultureInfo]::InvariantCulture
::PS $fmt = 'yyyy-MM-dd HH:mm:ss'
::PS function Read-Pairs([string]$path) {
::PS   $h = @{}
::PS   foreach ($l in [IO.File]::ReadAllLines($path, [Text.Encoding]::Default)) { $i = $l.IndexOf('='); if ($i -gt 0) { $h[$l.Substring(0, $i)] = $l.Substring($i + 1) } }
::PS   return $h
::PS }
::PS function Move-Safe([string]$from, [string]$to) {
::PS   for ($n = 0; $n -lt 30; $n++) { try { Move-Item -LiteralPath $from -Destination $to -Force -ErrorAction Stop; return } catch { Start-Sleep -Milliseconds 200 } }
::PS   Move-Item -LiteralPath $from -Destination $to -Force
::PS }
::PS $req = Read-Pairs $env:msyncRequest
::PS $runId = $req['run_id']
::PS function Put-Result([string]$state, [string]$detail) {
::PS   $lines = @('schema_version=1', ('run_id=' + $runId), ('state=' + $state), ('time=' + (Get-Date).ToString($fmt, $ci)), ('detail=' + $detail))
::PS   $tmp = $env:msyncResult + '.tmp'
::PS   [IO.File]::WriteAllLines($tmp, [string[]]$lines, [Text.Encoding]::Default)
::PS   Move-Safe $tmp $env:msyncResult
::PS }
::PS function Is-Active {
::PS   try { $cur = Read-Pairs $env:msyncRequest; return ($cur['run_id'] -eq $runId) } catch { return $true }
::PS }
::PS function Write-Lines([string]$path, $lines) {
::PS   $tmp = $path + '.tmp'
::PS   [IO.File]::WriteAllLines($tmp, [string[]]$lines, [Text.Encoding]::Default)
::PS   Move-Safe $tmp $path
::PS }
::PS try {
::PS   $server = $req['server']; $saving = $req['saving']; $machine = $req['machine'].Trim()
::PS   $safe = [regex]::Replace($machine, '[<>:"/\\|?*\x00-\x1f]', '_').TrimEnd([char[]]' .')
::PS   if (-not $safe) { Put-Result 'failed' 'noMachine'; exit 0 }
::PS   $correlFile = Join-Path $saving 'master\results\correl_latest.txt'
::PS   if (-not (Test-Path -LiteralPath $correlFile)) { Put-Result 'failed' 'noCorrelFile'; exit 0 }
::PS   $c = Read-Pairs $correlFile
::PS   if ($c.ContainsKey('error')) { Put-Result 'failed' 'correlError'; exit 0 }
::PS   $runTime = [datetime]::ParseExact($c['run_time'], $fmt, $ci)
::PS   $xlsx = $null
::PS   $waitEnd = (Get-Date).AddSeconds([int]$req['wait_xlsx_seconds'])
::PS   $xlsxRoot = Join-Path $saving 'master-correl'
::PS   while ($true) {
::PS     if (Test-Path -LiteralPath $xlsxRoot) {
::PS       $found = Get-ChildItem -LiteralPath $xlsxRoot -Recurse -File -Filter 'master-correl_*.xlsx' -ErrorAction SilentlyContinue | Where-Object { $_.LastWriteTime -ge $runTime.AddSeconds(-2) } | Sort-Object LastWriteTime -Descending | Select-Object -First 1
::PS       if ($found) { $xlsx = $found; break }
::PS     }
::PS     if ((Get-Date) -gt $waitEnd) { break }
::PS     Start-Sleep -Seconds 2
::PS   }
::PS   Put-Result 'sending' ''
::PS   $deadline = (Get-Date).AddMinutes([int]$req['retry_minutes'])
::PS   $retry = [int]$req['retry_seconds']
::PS   $rsq = [double]::Parse($c['r_squared'], $ci).ToString('0.0000', $ci)
::PS   while ($true) {
::PS     if (-not (Is-Active)) { exit 0 }
::PS     $reason = ''
::PS     try {
::PS       if (-not (Test-Path -LiteralPath $server -PathType Container)) { throw 'notConnected' }
::PS       $statusDir = Join-Path $server 'master\status'
::PS       [void](New-Item -ItemType Directory -Path $statusDir -Force)
::PS       $statusLines = @('schema_version=1', ('machine=' + $machine), ('status=' + $c['status']), ('r_squared=' + $rsq), ('record_time=' + $c['record_time']), ('file_name=' + $c['file_name']), ('written_time=' + (Get-Date).ToString($fmt, $ci)))
::PS       Write-Lines (Join-Path $statusDir ($safe + '_correl.status')) $statusLines
::PS       if ($xlsx) {
::PS         $destDir = Join-Path (Join-Path (Join-Path $server 'master-correl') $safe) $xlsx.Directory.Name
::PS         [void](New-Item -ItemType Directory -Path $destDir -Force)
::PS         $destFile = Join-Path $destDir 'master-correl_latest.xlsx'
::PS         Copy-Item -LiteralPath $xlsx.FullName -Destination ($destFile + '.tmp') -Force
::PS         Move-Safe ($destFile + '.tmp') $destFile
::PS       }
::PS       Put-Result 'ok' ''
::PS       exit 0
::PS     } catch {
::PS       $reason = 'error'
::PS       if ($_.Exception.Message -eq 'notConnected') { $reason = 'notConnected' }
::PS     }
::PS     Put-Result 'pending' $reason
::PS     if ((Get-Date) -gt $deadline) { Put-Result 'failed' 'timeout'; exit 0 }
::PS     $t = 0
::PS     while ($t -lt $retry) { Start-Sleep -Seconds 2; $t += 2; if (-not (Is-Active)) { exit 0 } }
::PS   }
::PS } catch {
::PS   try { Put-Result 'failed' 'batError' } catch { }
::PS }
