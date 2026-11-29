@echo off
REM ======================================================================
REM FILE    : file-search.bat
REM ANO     : Naghahanap ng file at folder sa Data source 2 at/o 3 ayon sa
REM           request ng macro (File Search sheet). Isang takbo kada Search
REM           (hindi tuloy-tuloy), kaya hindi naaapektuhan ang
REM           lot-tracking.bat. Basa lang ang Data source (Rule 7).
REM INPUT   : file-search.request.txt sa tabi ng bat (gawa ng macro).
REM           Mga linya (key=value): mode (name, date, latest), location
REM           (DS2, DS3, BOTH), keyword, basis (created, modified), start,
REM           end (yyyy-mm-dd hh:nn:ss), ds2, ds3, timeout (segundo), limit.
REM           Ang "-" ay nangangahulugang blangko.
REM OUTPUT  : file-search.result.txt sa tabi ng bat. Unang linya:
REM           #STATUS|status|total|more|missing  (status: OK, TIMEOUT,
REM           CANCELLED, ERROR). Susunod: oras|pangalan|F o D|DS2 o DS3|laki
REM           (D ay folder, laki -1). Pinakabago muna, hanggang limit.
REM           Isinusulat muna sa .tmp, tapos nire-rename.
REM STOP    : gumawa ng file-search.cancel sa tabi ng bat. Ibibigay pa rin
REM           ang nahanap na (partial) at status CANCELLED.
REM NOTE    : Mga entry lang sa mismong Data source (files at folders, hindi
REM           pumapasok sa loob ng subfolder). Hidden at system na entry ay
REM           nilalaktawan. Ang creation time ay kinukuha ng PowerShell.
REM           Ang Send ay hiwalay na bat (file-send.bat, macro task F2).
REM VERSION: v1 | 2026-11-28 | Unang version (macro task F1)
REM ======================================================================

setlocal EnableExtensions DisableDelayedExpansion

set "baseDir=%~dp0"
set "requestFile=%baseDir%file-search.request.txt"
set "resultTmp=%baseDir%file-search.result.tmp"
set "resultFile=%baseDir%file-search.result.txt"
set "cancelFile=%baseDir%file-search.cancel"
set "lockFile=%baseDir%file-search.lock"
set "mainRan="

2>nul (9>>"%lockFile%" call :main)
if not defined mainRan echo May tumatakbo nang file-search.bat. Isinara ang pangalawa.
endlocal
exit /b 0

REM ======================================================================
REM :main - ang buong takbo. Laging exit /b 0 ang labas.
REM ======================================================================
:main
set "mainRan=1"
if not exist "%requestFile%" goto :noRequest
call :readRequest
if not defined req_mode goto :badRequest
if not defined req_location goto :badRequest
if not defined req_basis goto :badRequest
if not defined req_timeout set "req_timeout=120"
if not defined req_limit set "req_limit=100"

set "fsMode=%req_mode%"
set "fsLoc=%req_location%"
set "fsKeyword=%req_keyword%"
set "fsBasis=%req_basis%"
set "fsStart=%req_start%"
set "fsEnd=%req_end%"
set "fsDs2=%req_ds2%"
set "fsDs3=%req_ds3%"
set "fsTimeout=%req_timeout%"
set "fsLimit=%req_limit%"
set "fsCancel=%cancelFile%"

if exist "%resultTmp%" del /q "%resultTmp%" >nul 2>&1

powershell -NoProfile -ExecutionPolicy Bypass -Command "$ErrorActionPreference='Stop'; try { $ci=[Globalization.CultureInfo]::InvariantCulture; $fmt='yyyy-MM-dd HH:mm:ss'; $sw=[Diagnostics.Stopwatch]::StartNew(); $tmo=[int]$env:fsTimeout; $lim=[int]$env:fsLimit; $mode=$env:fsMode; $kw=$env:fsKeyword; $useMod=($env:fsBasis -eq 'modified'); $s=[datetime]::MinValue; $e=[datetime]::MaxValue; if($mode -ne 'name'){ $s=[datetime]::ParseExact($env:fsStart,$fmt,$ci); $e=[datetime]::ParseExact($env:fsEnd,$fmt,$ci) }; $src=@(); if($env:fsLoc -eq 'DS2' -or $env:fsLoc -eq 'BOTH'){ $src+=,@('DS2',$env:fsDs2) }; if($env:fsLoc -eq 'DS3' -or $env:fsLoc -eq 'BOTH'){ $src+=,@('DS3',$env:fsDs3) }; $st='OK'; $miss=@(); $all=New-Object System.Collections.ArrayList; $n=0; foreach($d in $src){ if(-not (Test-Path -LiteralPath $d[1])){ $miss+=$d[0]; continue }; foreach($i in @(Get-ChildItem -LiteralPath $d[1] -Force -ErrorAction SilentlyContinue)){ $n++; if($sw.Elapsed.TotalSeconds -gt $tmo){ $st='TIMEOUT'; break }; if((($n -band 63) -eq 0) -and (Test-Path -LiteralPath $env:fsCancel)){ $st='CANCELLED'; break }; if($i.Attributes -band 6){ continue }; if($useMod){ $t=$i.LastWriteTime }else{ $t=$i.CreationTime }; if($mode -eq 'name'){ if($i.Name.IndexOf($kw,[StringComparison]::OrdinalIgnoreCase) -lt 0){ continue } }else{ if(($t -lt $s) -or ($t -gt $e)){ continue } }; $k='F'; $z=[string]$i.Length; if($i.PSIsContainer){ $k='D'; $z='-1' }; [void]$all.Add([pscustomobject]@{T=$t;N=$i.Name;K=$k;L=$d[0];Z=$z}) }; if($st -ne 'OK'){ break } }; $sorted=@($all | Sort-Object -Property T -Descending); $more=0; if($sorted.Count -gt $lim){ $more=1 }; '#STATUS|'+$st+'|'+$sorted.Count+'|'+$more+'|'+($miss -join ','); foreach($r in ($sorted | Select-Object -First $lim)){ $r.T.ToString($fmt,$ci)+'|'+$r.N+'|'+$r.K+'|'+$r.L+'|'+$r.Z } } catch { '#STATUS|ERROR|0|0|' + $_.Exception.Message.Replace('|','/') }" >"%resultTmp%" 2>nul

if not exist "%resultTmp%" goto :psFailed
set "tmpSize=0"
for %%S in ("%resultTmp%") do set "tmpSize=%%~zS"
if "%tmpSize%"=="0" goto :psFailed
move /y "%resultTmp%" "%resultFile%" >nul 2>&1
exit /b 0

:noRequest
call :writeStatus ERROR "Walang request file."
exit /b 0

:badRequest
call :writeStatus ERROR "Kulang o sira ang request file."
exit /b 0

:psFailed
call :writeStatus ERROR "Hindi tumakbo ang PowerShell."
exit /b 0

REM ======================================================================
REM :readRequest - binabasa ang request file sa mga variable na req_...
REM ======================================================================
:readRequest
for %%V in (mode location keyword basis start end ds2 ds3 timeout limit) do set "req_%%V="
for /f "usebackq tokens=1,* delims==" %%K in ("%requestFile%") do set "req_%%K=%%L"
exit /b 0

REM ======================================================================
REM :writeStatus - isinusulat ang result file na may status lang
REM   %1 = status (ERROR), %2 = mensahe
REM ======================================================================
:writeStatus
>"%resultTmp%" echo #STATUS^|%~1^|0^|0^|%~2
move /y "%resultTmp%" "%resultFile%" >nul 2>&1
exit /b 0
