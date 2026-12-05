# TASKS

## NEXT
Test ni Ceron sa PC: T01 (1 png kada row + scroll), T03 (Endorsement tab sa Dashboard), T05 (slider_monitor.bat), T21, T22, T06, T07 hanggang T13. Pagkatapos, T14 pataas.

## LIST
[~] T01 Endorsement layout: row1 header (1 col) / row2 Reading + Chart (2 cols) /
        row3 Trend + Master trend (2 cols) / row4 footer (1 col). Gayahin ang Lot Monitoring.
        Trend at Master trend: ipakita ang isang png kada parameter (trend_<Param>.png,
        master_trend_<Param>.png; 6 parameter: Mean Offset, Stdev, CV, Slope, Intercept, R2)
        UPDATE (2026-12-03): 1 png kada ROW (1 col) na may scroll bar sa screen. Sa PDF / print walang scroll,
        kaya compact na 2 col (EndorsementCard.MetricColumns / MetricMaxHeight / MetricScroll).
[~] T02 Slider_lapping: full screen (Maximized)
[~] T03 Endorsement sa Dashboard, A-lite (walang bagong BAT; read-only; binabasa ang Server path)
        - Dashboard: bagong tab "Endorsement" (Dashboard\EndorsementTab.*), parehong pahina ng T01
          (naka-link ang EndorsementPage.xaml, EndorsementPage.xaml.cs at EndorsementCard.cs sa Dashboard.csproj)
        - PRINT / EMAIL / Reports folder: pinakabagong Endorsement_*.pdf sa [Server path]\endorsement\ (DashReport)
        - Walang Save PDF sa Dashboard; nasa TDK-TPC pa rin ang auto-save sa palitan ng shift at ang SAVE PDF
        - Shift times: isinusulat ng TDK-TPC sa [Server path]\settings\shift_times.json (ServerShift.cs; sa Save ng
          Settings at sa pagsisimula ng Endorsement tab); binabasa ng Dashboard (DashShift). Walang file = default na oras
[x] T04 Basahin ang improvement.xlsx at ilista ang items (T05 pataas)
[~] T05 Settings: ayusin ang error ng monitor bat (slider_monitor.bat)
        Sanhi (malamang): LF-only ang mga .bat sa repo; ang cmd.exe ay puwedeng pumalpak sa label (goto :found). Ginawang CRLF ang lahat ng .bat,
        may .gitattributes (*.bat text eol=crlf) para hindi bumalik. Hinahanap na rin ng bat ang exe sa publish\ at bin\Release / bin\Debug,
        at ipinapakita ang lahat ng pinaghanapan kapag wala.
[~] T06 Master unit tab: wala pa ang tab; gawing automatic (Saving at Server path)
        Bagong tab na "Master Unit" (huling tab; MasterUnitView.xaml/.cs): Standard reading, Last update, bilang ng master slider,
        naghihintay na runs, table ng average kada barcode, at Open Saving / Server folder. Awtomatiko ang compute (detector, Data source 4,
        pagkatapos ng PASS Calibration) at ang resulta ay nasa Saving path at Server path (master_unit); kusang nag-a-update ang tab.
        Hindi ginalaw ang compute (MasterUnitProcessor).
[~] T07 Trend: tiyaking automatic ang trend at master trend; isang png kada parameter
        Nasa code na (mula sa naunang batch): auto trend + master trend pagkatapos ng Master correl export; isang png kada parameter. Hinihintay ang test.
[~] T08 Trend: option para palitan ang data point (hal. 11/07); kasunod din ang master trend
        Nasa code na: Set sa Records of the day ay nagpapalit ng point sa Trend at Master trend (kusang ina-update ang files). Hinihintay ang test.
[~] T09 Trend at master trend: zoom in/out kada chart
        Nasa code na: zoom - / + / 100% at Ctrl + gulong kada chart sa Trend tab. (Endorsement: pindot sa chart = dialog, T21.)
[~] T10 Trend: gawing dialog ang "records of the day"; alisin ang nasa baba
        Nasa code na: Records of the day ay dialog na; inalis na sa ibaba ng page.
[~] T11 Master at Calibration: shift dropdown, automatic ayon sa shift settings
        Nasa code na: sumusunod ang shift dropdown ng Master at Calibration sa Shift settings (FollowCurrentShift).
[~] T12 Master: pagpindot ng Correl, automatic na ang compare vs previous;
        layout ng Correl at Compare = 1 row, 2 cols
        Nasa code na: Correl = auto Compare vs previous; Correl at Compare = 1 row, 2 cols.
[~] T13 Calibration correl: walang lumalabas na result pagkatapos ng auto calibration correl
        Hindi ma-reproduce dito (walang data/Windows). Dating tahimik na lumalabas ang auto correl kapag busy pa ang tab o wala ang Data source 1 (walang result). Ngayon: hihintay hanggang 60 segundo, may mensahe sa screen at may log sa error.log. Kung may nangyari pa, ipadala ang error.log.
[ ] T14 Lot tracking / Lot monitoring: columns (Date, Lot unit, Wafer, Rowbar no., Block,
        Machine name, Receive time, End time, Barcode, Operator, Bar type, Remarks, Status, Tag);
        sariling sub folder sa Saving at Server path (LOT MONITORING)
[ ] T15 Lot tagging: add/remove tag sa Settings; sub folder kada tag-name; 2 modes: ALL / NEW
[ ] T16 Dashboard: gumawa ng desktop shortcut kapag kumpleto na ang path (tulad ng Slider_lapping)
[ ] T17 Dashboard: dagdag na Master unit monitoring
[ ] T18 Dashboard: ihiwalay ang Lot tracking ng bawat machine
[ ] T19 Dashboard Settings: alisin ang Data source (tanong: para saan ito?);
        password sa Games (tingnan kung gumagana na)
[ ] T20 Games: walang laro na kusang magsisimula; kailangang i-click ang START (tingnan kung gumagana na)

[~] T21 Endorsement (TDK-TPC at Dashboard): pindot sa chart (Master chart, Trend, Master trend) = bubukas sa dialog (Ctrl + gulong = zoom,
        double-click = fit, Esc = isara). Nasa EndorsementPage.xaml.cs (Chart_Click), iisang code para sa dalawa.
[~] T22 Trend: sariling subfolder ang Trend at Master trend, sa Saving path at Server path (TrendExport.TrendFolder / MasterTrendFolder):
        [trend]\trend\ = trend_latest.png, trend_<Parameter>.png, [petsa]\trend-....xlsx
        [trend]\master_trend\ = master_trend.xlsx, master_trend.png, master_trend_<Parameter>.png
        Ang mga lumang file sa dating lugar ay kusang inililipat sa susunod na export; hanggang doon, binabasa pa rin ng Endorsement at Dashboard
        ang dating lugar (fallback).

## NOTES (desisyon ni Ceron)
- Focus muna sa Endorsement (T01 hanggang T03).
- T03: opsyon A: ilipat ang buong Endorsement, kasama ang Save PDF, Print at Email. Kailangang bukas ang Dashboard sa palitan ng shift para sa auto-save ng PDF.
- T02: Maximized (hindi borderless).
- T01 at T02: [~] = tapos na ang code, hinihintay ang test ni Ceron sa PC (hindi napatunayan ang build).
- T01: grid ng 6 png kada panel (2 cols x 3 rows); footer = Lot monitoring.
- T01 (2026-12-03): trend at master trend = 1 png kada row na may scroll bar. T03: sumang-ayon sa A-lite ("okay go sa recommendations").
- T03: hindi na kailangang bukas ang Dashboard sa palitan ng shift (ang TDK-TPC ang gumagawa ng PDF).
- T03: hindi napatunayan ang build (walang dotnet sa pinagbuuan). Ang GitHub Actions (publish.yml) ang unang makakapag-check.
- Sheet2 ng xlsx: MWW 1 at MWW 2, "madaming data" (walang detalye pa).

## SHEET 2 (improvement.xlsx, simula sa taas pababa)
[~] S2-01 Ongoing measurement (TDK-TPC): nasa code na (X button disabled, taskbar icon pula, dialog + lock ng tab, banner sa Endorsement). Detection: Data source 1 = Master / Calibration, Data source 4 = Master Unit, Data source 2/3 = Lot (indication lang). Hinihintay ang test.
[~] S2-02 Endorsement: Trend ay may Open Path Directory na rin; ang Master trend sa screen ay naka-zoom in (buong taas ng chart) na may horizontal scroll at nakatutok sa pinakabagong data. Sa PDF / print, kapareho ng dati (kasya sa pahina). Iisang code para sa TDK-TPC at Dashboard.
[~] S2-03 (2026-12-04) Dashboard: (a) dark console theme ay naka-apply na (DashTheme); ngayon dark-safe na rin ang TextBox / ComboBox (InputBrush sa Theme.xaml; ModernCombo sa Lot filters). (b) Master & Calibration chart: mas malaki (1.7* na column, MinHeight 420) at pindot = dialog (Chart_Click). (c) Refresh = pill button na may umiikot na symbol habang nagre-refresh; Auto-refresh = switch. (d) Font ng table: header 11 semibold, cell 13.5, row 40; GreenButton Segoe UI Semibold. (e) Bilis ng update ng Machines: poll kada 2 segundo (dati 5); DashLoader: mabilis na tier (status, ongoing, lot, master unit) kada refresh, mabigat na tier (Master / Calibration xlsx, trend, larawan) kada 6 segundo; light render = machine cards, Machines table at lot lang ang ina-update (hindi nare-reset ang scroll ng Trend); detector ng TDK-TPC 3 segundo (dati 5). Hindi pa na-build.
[ ] S2-04 Endorsement xlsx (auto create), Dashboard Lot Tracking (groups, cards, tag filter, search wafer), Lot Tracking editable values, update-all, laro.
[~] S2-05 (2026-12-04) Build errors/warnings sa Dashboard naayos (using Media, new keyword, null). Master & Calibration: ibinalik ang dating header (Machine, Type, Status, Record, Shift, R Square, Slope, Intercept, AVG); ang lot header (Date...Tag) ay nasa Lot tracking na, may Tag filter at Search wafer.
[~] S2-06 (2026-12-04) Games: fading dialog kung sino ang susunod (Dama: WHITE / BLACK PLAYER, Tic-Tac-Toe: X / O MOVE, Memory: PLAYER n GUESS, Chess); Tic-Tac-Toe: ang huling nanalo ang unang gagalaw, 5 sunod na panalo = pangalawa na siya; Memory: 6x6 (18 pares), 30 segundo kada player; Snake: 28x28, tumatagos sa pader, sariling katawan lang ang ikamamatay; bagong Chess (check / checkmate / stalemate; walang castling at en passant pa; perft 1-4 = 20 / 400 / 8902 / 197281, tama) at Bomber Man (25x17, 5 kalaban); Ctrl + I = itago ang Games, dalawang beses na Ctrl sa Dashboard = ibalik (hindi na modal ang Games). HINDI PA: create / add-to group, auto group + CSV kada wafer, editable lot values, update-all (hinihintay ang desisyon ni Ceron).
[~] S2-07 (2026-12-04) Dashboard: machine cards (isang card kada machine: pangalan, status, lot details, progress bar, scroll). Gray = IDLE, red = ONGOING MEASUREMENT, yellow = ALMOST DONE (90% pataas), green = DONE (15 min). Progress = slider count ng data file / bar type (LB 90, MB 70). Itinago ang dating 5 KPI cards. Hindi pa na-build.
[~] S2-08 (2026-12-04) Dashboard > Endorsement > Trend: bawat chart ay buong lapad at nasa kaliwa (walang MaxHeight sa screen, kapareho ng Master trend); ang pangalan ng chart = Sender name na naka-set sa Slider_lapping Settings + pangalan ng value (Trend limits), hal. "SENDER1  -  Mean Offset" (DashEndorsement.Metrics namePrefix). Report (PDF / print) hindi nagbago. Hindi pa na-build.
[~] S2-09 (2026-12-04) Dashboard > Settings > Games password: default CeronMatthewCalsena@123456789, naka-save sa [Server path]\settings\games_password.lock (GamesLock.cs; AES-256-CBC + HMAC, key = lock password). Kusang ginagawa ng Dashboard kapag wala pa. Ang tanging paraan para palitan ay palitan ang lock file: Dashboard\games_lock.bat / games_lock.ps1 (hinihingi ang lock password). Walang palitan ng password sa Settings. Hindi na ginagamit ang Windows (SINET) password. Hindi pa na-build / na-test sa Windows.

[~] S2-10 (2026-12-04) Mga dating hindi pa tapos: (a) Layout: nakatago na pala ang button (LayoutVariants.InitLayouts, Classic lang), kaya walang gagawin. (b) Group = Wafer, awtomatiko (LotTracker.AutoGroup); inalis (nakatago) ang manual Groups at Per tag sa Slider_lapping Lot tracking. (c) CSV kada wafer: [Saving]\lot_groups\[wafer]\[PC]\[wafer].csv at [Server]\sender\[PC]\[Sender]\lot_groups\[wafer]\[wafer].csv (LotTracker.SaveGroups; isinusulat lang kapag nagbago). (d) MEAS. NO. column (ilang beses nang nasukat ang lot unit sa machine) sa Slider_lapping at Dashboard Lot tracking, at sa CSV. (e) Update_App.bat: isang click na update ng TDK-TPC at Dashboard (zip galing sa argument, UPDATE_SOURCE.txt, o GitHub release latest-build). Hindi pa na-build / na-test.

[~] S2-11 (2026-12-04) Slider_lapping Lot tracking (AE873-AE889): (a) Editable Status: STATUS dropdown + SET STATUS (automatic / ONGOING / DONE); kapag ang user ang nagtakda, hindi na ginagalaw ng auto Method A / B (LotRow.StatusManual); "(automatic)" = balik sa auto. (b) Automatic Tag: DONE na ang slider count ay hindi 90 (LB) / 70 (MB) = "Incomplete" (LotTracker.AutoTag); kapag kumpleto na pala, inaalis ang awtomatikong tag; kapag ang user ang pumili ng tag, hindi na ginagalaw (TagManual); "(no tag / automatic)" = balik sa auto. (c) ATTACH IMAGE: kinokopya na ang larawan sa [Saving]\\lot_tracking\\images\\[PC] at [Server]\\sender\\[PC]\\[Sender]\\lot_tracking\\images (Mirror.CopyFile, may Resync kapag offline ang server); Dashboard Lot tracking: bagong IMAGE column, VIEW = bubukas ang larawan (Esc = isara). (d) "UPDATING" indicator kada row: habang ONGOING, binabasa ang oras ng DATA file at slider count kada 5 segundo (LotRow.UpdatedAt / Sliders, kaya gumagalaw na rin ang progress bar sa machine card); sa Dashboard, "ONGOING \u00B7 UPDATING" kapag may pagbabago sa file sa loob ng 45 segundo. (e) Path ng Data source 2 at 3 ay nakikita na sa taas ng Lot Tracking page. Hindi pa na-build / na-test sa Windows.

## SHEET 2: HINDI PA NAI-IMPLEMENT (audit 2026-12-04, simula sa taas)
[ ] Z832-Z836 Dashboard Lot tracking: manual Add to group / Remove from group (Actions column) - hindi na kailangan dahil awtomatiko na ang group = wafer; hinihintay ang pasya ni Ceron kung gusto pa rin.
[~] Z845-Z849 Machine cards: dagdag na linya na "Measurement 1x / 2x / 3x" (Meas. No. ng lot unit sa machine, kapareho ng Lot tracking) sa lot details ng card. ASSUMPTION: iyon ang ibig sabihin ng 1x-3x; kung iba (hal. master unit runs, RunsNeeded = 5), sabihin kay Claude. Hindi pa na-build.
[~] AE873-AE889 Slider_lapping Lot tracking: tapos na ang code ng editable Status, Tag automatic, attached image sa Dashboard, path ng data sources, "updating" indicator (tingnan ang S2-11). BARCODE na pumapalit sa existing = nandoon na (SET BARCODE). Cut-off na text sa inputs (2026-12-04): walang screenshot, kaya ang napatunayan lang sa code ay ang Tag filter ng Dashboard Lot tracking (Width 150 ay mas maliit kaysa sa "Passed with remark" + margins): ginawang MinWidth 200. Kung may iba pang cut-off, magpadala ng screenshot.
[~] Master unit progress bar (Z847, 2026-12-04): isinusulat ng TDK-TPC (MasterUnitProcessor.WriteProgress, sa detector kapag may Data source 4) ang [Saving|Server]\master_unit\master_unit_progress.json (barcode, ilang run na ang tapos sa 5, may tumatakbo pa); binabasa ng Dashboard (DashLoader, fast tier) at ipinapakita sa machine card kapag Master Unit ang ongoing: "Master unit [barcode] / Run n of 5", progress bar, dilaw na ALMOST DONE sa huling run. Hindi pa na-build.
[~] A287/A344 Daily Check result (code review 2026-12-04): tama ang daloy: After muna, Before (Daily Check) kapag blangko ang After (GetActualSource); kasama sa detector (auto correl), Calibration correl, compare at repeatability; may label na "(Daily Check)". Inayos: (a) kapag may Before group pero iba ang bilang ng barcode kaysa After, dating tahimik na nilalaktawan ang Daily Check; ngayon may malinaw na mensahe kapag wala nang ibang record (CalibrationLayout.BeforeMismatch). (b) Ang Master unit (kondisyon 5.2: kumpleto at PASS ang calibration) ay hindi na na-t-trigger ng Daily Check PASS; ang batayan ay ang pinakabagong BUONG Calibration (After): MachineStatus.LastFullCalibrationPass. Ang Last Calibration KPI ay nagpapakita pa rin ng pinakabagong record (kasama ang Daily Check). Hindi pa na-build / na-test sa Windows; kailangan pa ng totoong Daily Check file para ma-verify.
Tapos na (code, hinihintay ang test): ongoing measurement (S2-01), trend/master trend (S2-02, S2-08), dark theme at design (S2-03), header (S2-05), games (S2-06), machine cards (S2-07), Endorsement xlsx (isang sheet kada machine), Games password (S2-09), S2-10.

[~] S2-12 (2026-12-04) Games password sa Slider_lapping Settings: bagong section "Dashboard Games password" (SettingsView, GamesLockFile.cs): nakikita ang default Games password at ang lock password; para magpalit, ilagay ang lock password + bagong Games password, Apply (sinusulat ang [Server path]\settings\games_password.lock, kapareho ng format ng Dashboard\GamesLock.cs) o Reset to default. Hindi ginalaw ang Dashboard (ito pa rin ang bumabasa ng lock file). Hindi pa na-build / na-test sa Windows.
[~] S2-13 (2026-12-04) Dashboard Lot tracking: (a) MACHINE filter = hiwalay na tingin sa lot tracking ng bawat machine (All machines / isa-isa); (b) GROUP column (group = wafer, awtomatiko). HINDI PA: manual Create group / Add to group / Remove from group (Actions column, Z832-Z836) - hinihintay ang pasya ni Ceron kung gusto pa rin kahit awtomatiko na ang group = wafer. Hindi pa na-build.

[~] S2-14 (2026-12-04) Dashboard Lot tracking, manual group (Z832-Z836; sagot ni Ceron na "OO"): toolbar na "Create group" (title), "Add selected to [group] ADD" (isa o maraming napiling row, Ctrl / Shift + click), "REMOVE FROM GROUP" at ACTIONS column na may REMOVE kada row (kapag manual ang group). Ang Dashboard ay nagsusulat na ngayon (hindi na purong read-only) ng dalawang maliit na file lang: [Sender folder]\lot_tracking\group_overrides.json (row Id -> group) at [Server path]\lot_groups\group_titles.json (mga ginawang group). Ang TDK-TPC (LotTracker.ApplyGroupOverrides, kasama sa lot refresh) ang naglalapat nito sa lot_tracking.json (LotRow.GroupManual; hindi na ginagalaw ng AutoGroup), kaya nakikita rin sa Slider_lapping; kapag inalis sa group, balik sa awtomatikong group = Wafer. Ang CSV kada group (lot_groups\[group]\...) ay sumusunod din sa manual group. Kailangang bukas ang TDK-TPC ng machine para mailapat sa lot_tracking.json; habang hindi pa, ipinapakita na agad ng Dashboard ang group mula sa group_overrides.json. Hindi pa na-build / na-test sa Windows.

[~] S2-15 (2026-12-04) Slider_lapping Lot tracking > Selected rows: cut-off ang text sa BARCODE / OPERATOR / REMARKS / Group name inputs (screenshot). Sanhi: ang global na TextBox style ay may Padding 8,6 kaya ang content host ay masikip sa Height 34. Ayos: Padding 10,0 + VerticalContentAlignment Center sa apat na TextBox ng LotView.xaml, at 320 ang lapad ng input column (dati 260). Hindi ginalaw ang global style. Hindi pa na-build / na-test sa Windows.

[~] S2-16 (2026-12-04) Games password at LOCK password: ang Slider_lapping Settings lang ang makakapag-set ng dalawa (Dashboard Games password section: Current lock password, New Games password + confirm, New lock password + confirm, Apply; Reset Games password to default). Lock file V2 ([Server]\settings\games_password.lock): Games password naka-encrypt gamit ang panloob na AppKey (para mabasa ng Dashboard), ang lock password ay LockSalt + LockHash (PBKDF2) na kasama sa MAC. Lumang V1 na file ay tinatanggap (lock password = default M@y121997 hangga't hindi napapalitan). Inalis ang Dashboard\games_lock.bat / games_lock.ps1 (hindi na kailangan; at hindi na tugma sa V2). Ang Dashboard ay bumabasa lang at hindi alam ang lock password. Paalala: ang AppKey ay nasa code ng dalawang app, kaya proteksyon ito laban sa kusang pagpalit, hindi laban sa taong may source code. Hindi pa na-build / na-test sa Windows.

[~] S2-17 (2026-12-04) X at Y scrolling sa tables (kung kailangan): Dashboard - lahat ng DataGrid ay may Y at X scroll Auto (App.xaml) at may MinWidth ang bawat star column (Machines, Master & Calibration, Lot tracking) kaya lumalabas ang X scroll kapag makitid ang window (dati nagsisiksikan at naputol ang text). Slider_lapping - Master, Calibration at Trend tables (MGrid / TGrid) ay may Y scroll na rin (MaxHeight 480) bukod sa X; ang mouse wheel ay sa table muna, tapos sa page kapag nasa dulo na (GridScroll.cs). Ang Lot tracking, Master unit at Search files tables ay may X at Y Auto na dati pa. Hindi pa na-build / na-test sa Windows.

## SHEET 3 (improvement.xlsx, 2026-12-05) - hindi pa na-build / na-test sa Windows (walang dotnet sa pinagbuuan)
[~] S3-A1 Search wafer error ("Can only change SelectedItems collection in multiple selection modes", B462/AA469): ang pagbasa at pagbalik ng selection sa Dashboard Lot tracking ay nasa try na (MainWindow.xaml.cs ApplyLotFilter).
[~] S3-A2 "Could not refresh. See the log" (BA225): ipinapakita na ang mismong error at ang path ng log (dashboard.log).
[~] S3-A3 Maling ongoing (AF66, AF119, AF172, E715, BA227): OngoingProbe.HasActiveLot ay DATA csv lang (hindi _Time, hindi LastWriteTime ng folder); stale na ongoing.json sa Dashboard: 60 segundo (dati 180). HYPOTHESIS: kung may non-barcode na csv sa Data source 2/3 na paulit-ulit na isinusulat ng machine, lalabas pa rin ang UNKNOWN-n; ipadala ang listahan ng files ng Data source 2/3 kapag nangyari ulit.
[~] S3-A4 Master na napagkakamalang Calibration (A416): Calibration lang kapag header barcode >= 27 (CalibrationConfig.BarcodeMin); mas kaunti = Master.
[~] S3-A5 Dashboard Lot table (AB673): DONE = green row, ONGOING = red row.
[~] S3-B Lot tracking group tables (BA682): SHIFT | LOT UNIT (wafer) | MACHINE | DATE. Dashboard: isang table kada group sa ilalim ng Lot tracking (Dashboard\LotGroups.cs), NEW chip + "n new group(s) v" (lokal lang, nawawala kapag in-click o pagkalipas ng 2 oras), RENAME = display name lang (names.json sa [Sender]\group_lot_monitoring; key ay hindi nagbabago). Manual Create / Add / Remove group ay nakatago (code ay nandoon pa). TDK-TPC: isang xlsx kada group (LotMonitoring.cs GroupLotMonitoringExport) sa [Saving]\group_lot_monitoring\[PC]\ at [Server]\sender\[PC]\[Sender]\group_lot_monitoring\; ina-update lang kapag may nagbago. Hati ang group kapag nagpalit ng shift. Pinakabagong 40 group lang ang ipinapakita (bilis).
[~] S3-A6 (BA271) Dashboard > Master & Calibration: may scroll up / down na ang buong tab, kaya makikita ang buong chart (taas ng chart 560).
[ ] S3-NOT-YET: BA313 BAT para sa continuous reading ng Dashboard sa server (may dashboard_reader.bat na, para sa Data source tab); CT356/FD357/FD405 Master ongoing indication at pag-update ng Dashboard; B512 DONE agad habang ongoing (Method A: may bagong file = tapos na ang nauna) at walang rowbar info sa card; C673 maling END TIME. Kailangan ng log / sample na file para ma-reproduce.
