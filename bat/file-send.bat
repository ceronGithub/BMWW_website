@echo off
REM ======================================================================
REM FILE   : file-send.bat
REM ANO    : Kinokopya ang mga napiling file at folder ng File Search sa
REM          Send to folder. KOPYA lang: hindi inililipat at hindi binubura
REM          ang source. Pinapatakbo ito ng macro (nakatago); huwag buksan
REM          nang mano-mano.
REM INPUT  : file-send.request.txt (target, overwrite, at mga item)
REM          Ang bawat item: item=row^|F o D^|source path^|pangalan
REM OUTPUT : file-send.result.txt (isinusulat habang tumatakbo)
REM            #STATUS^|RUNNING, DONE, CANCELLED o ERROR^|tapos^|kabuuan^|msg
REM            row^|SENT, SKIPPED o FAILED^|NOSRC, NAME o COPY
REM          Cancel: kapag may file-send.cancel, hihinto pagkatapos ng
REM          kasalukuyang item.
REM NOTE   : Ang PowerShell code ay nasa ilalim ng file na ito, sa mga
REM          linyang nagsisimula sa "::PS " (hindi iyon binabasa ng cmd).
REM          Isang takbo lang sa isang pagkakataon (file-send.lock).
REM          Ang Overwrite Off ay SKIPPED kapag may kapareho nang pangalan.
REM          Ang pangalan sa result ay wala; row number lang ang gamit.
REM VERSION: v1 ^| 2026-11-29 ^| Unang version (macro task F2c)
REM ======================================================================
setlocal EnableExtensions DisableDelayedExpansion
set "baseDir=%~dp0"
set "fsSelf=%~f0"
set "fsRequest=%baseDir%file-send.request.txt"
set "fsResult=%baseDir%file-send.result.txt"
set "fsResultTmp=%baseDir%file-send.result.tmp"
set "fsCancel=%baseDir%file-send.cancel"
set "lockFile=%baseDir%file-send.lock"
set "mainRan="
2>nul (9>>"%lockFile%" call :main)
if not defined mainRan echo May tumatakbo nang file-send.bat. Hindi nagsimula ang pangalawa.
endlocal
exit /b 0

:main
set "mainRan=1"
if not exist "%fsRequest%" goto :noRequest
powershell -NoProfile -ExecutionPolicy Bypass -Command "$c = Get-Content -LiteralPath $env:fsSelf | Where-Object { $_.StartsWith('::PS ') } | ForEach-Object { $_.Substring(5) }; Invoke-Expression ($c -join [Environment]::NewLine)" >nul 2>&1
if not exist "%fsResult%" call :writeError PS
exit /b 0

:noRequest
call :writeError REQUEST
exit /b 0

:writeError
>"%fsResultTmp%" echo #STATUS^|ERROR^|0^|0^|%~1
move /y "%fsResultTmp%" "%fsResult%" >nul 2>&1
exit /b 0

REM ---------------- PowerShell code (huwag galawin ang prefix) ----------------
::PS $ErrorActionPreference = 'Stop'
::PS $req = $env:fsRequest
::PS $res = $env:fsResult
::PS $tmp = $env:fsResultTmp
::PS $cancel = $env:fsCancel
::PS $rows = New-Object System.Collections.ArrayList
::PS function Save-Result($status, $done, $total, $msg) {
::PS   $lines = New-Object System.Collections.ArrayList
::PS   [void]$lines.Add('#STATUS|' + $status + '|' + $done + '|' + $total + '|' + $msg)
::PS   foreach ($r in $rows) { [void]$lines.Add($r) }
::PS   [IO.File]::WriteAllLines($tmp, [string[]]$lines.ToArray(), [Text.Encoding]::ASCII)
::PS   for ($i = 0; $i -lt 30; $i++) {
::PS     try { Move-Item -LiteralPath $tmp -Destination $res -Force -ErrorAction Stop; break }
::PS     catch { Start-Sleep -Milliseconds 100 }
::PS   }
::PS }
::PS try {
::PS   $target = ''
::PS   $over = $false
::PS   $items = @()
::PS   foreach ($l in [IO.File]::ReadAllLines($req, [Text.Encoding]::Default)) {
::PS     if ($l.StartsWith('target=')) { $target = $l.Substring(7) }
::PS     elseif ($l.StartsWith('overwrite=')) { $over = ($l.Substring(10) -eq '1') }
::PS     elseif ($l.StartsWith('item=')) { $items += $l.Substring(5) }
::PS   }
::PS   $total = $items.Count
::PS   Save-Result 'RUNNING' 0 $total ''
::PS   if (-not (Test-Path -LiteralPath $target -PathType Container)) {
::PS     Save-Result 'ERROR' 0 $total 'TARGET'
::PS     exit 0
::PS   }
::PS   $done = 0
::PS   $final = 'DONE'
::PS   foreach ($it in $items) {
::PS     if (Test-Path -LiteralPath $cancel) { $final = 'CANCELLED'; break }
::PS     $p = $it.Split('|')
::PS     $row = $p[0]; $kind = $p[1]; $src = $p[2]; $name = $p[3]
::PS     $code = 'SENT'
::PS     $detail = ''
::PS     try {
::PS       if ($name.Length -eq 0 -or [IO.Path]::GetFileName($name) -ne $name) { throw 'NAME' }
::PS       if (-not (Test-Path -LiteralPath $src)) { throw 'NOSRC' }
::PS       $dest = Join-Path $target $name
::PS       if ((Test-Path -LiteralPath $dest) -and (-not $over)) { $code = 'SKIPPED' }
::PS       if ($code -eq 'SENT') {
::PS         if ($kind -eq 'D') { Copy-Item -LiteralPath $src -Destination $target -Recurse -Force -ErrorAction Stop }
::PS         else { Copy-Item -LiteralPath $src -Destination $target -Force -ErrorAction Stop }
::PS       }
::PS     }
::PS     catch {
::PS       $code = 'FAILED'
::PS       $m = $_.Exception.Message
::PS       if ($m -eq 'NAME' -or $m -eq 'NOSRC') { $detail = $m } else { $detail = 'COPY' }
::PS     }
::PS     [void]$rows.Add($row + '|' + $code + '|' + $detail)
::PS     $done++
::PS     Save-Result 'RUNNING' $done $total ''
::PS   }
::PS   Save-Result $final $done $total ''
::PS }
::PS catch {
::PS   Save-Result 'ERROR' 0 0 'BAT'
::PS }
