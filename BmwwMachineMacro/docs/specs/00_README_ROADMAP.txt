BMWW MACHINE MACRO - SPECS NA NAAYOS AYON SA PAGKAKASUNOD NG GAGAWIN
Petsa ng pag-aayos : 2026-11-30
Batay              : zip na specs__1_.zip at ang macro branch ng BMWW_website
(Walang binago sa laman ng kahit anong spec. Pinangalanan at inilipat lang.)

==================================================
PAANO BASAHIN
==================================================
- Ang bawat folder ay isang YUGTO. Gawin ayon sa numero ng folder.
- Ang unang titik at numero ng file (B1, C1...) ay ang pagkakasunod sa loob.
- Ang ARCHIVE_LUMA_NA ay mga lumang version at duplicate. Huwag gamitin;
  nandoon lang para may kopya.
- Ang batayan ng lahat: 00_new_macro_procedure.txt (ang orihinal na utos).

==================================================
STATUS NG BAWAT YUGTO (ayon sa repo, 30 Nov 2026)
==================================================
00_PUNDASYON_TAPOS_NA   Settings, Lot Tracking, Hold Lots, File Search
   Halos tapos na sa repo. Mga kulang pa (maliliit):
   - Lot Tracking: banner na "Previously measured", Measurement # sa
     lahat ng machine, lot_index.txt
   - Hold Lots: Export Open to Excel
   - Settings: validation na natatangi ang Machine name
   - Clock diff warning sa VBA (nasa server-sync.bat na ang computation)

01_UNA_MASTER   B1_master_v1.txt           <-- ITO ANG SUSUNOD
   Tapos: M1 Master Correl (+ export at sync sa server)
   Kulang:
     M2 Compare sliders: compare mode sa master-analyze.bat, result file,
        export, at <machine>_compare.status
     M3 Repeatability: mode sa BAT, per barcode at readings table, export
   Mga tanong na sasagutin bago i-code (seksyon 12 ng B1):
     #2 puwang sa shift  #4 lokasyon ng server folder
     #6 Night shift na lumampas ng hatinggabi
   (#1 PowerShell: nakasulat na sa A ang BAT, kaya ituloy)

02_CALIBRATION   C1_calibration_v1.txt
   Wala pang code. Gawin pagkatapos ng Master, kasi halos kapareho ito.
   Karagdagang tanong: #3 status sa Dashboard, #4 isang BAT o dalawa,
   #6 Daily Check.

03_BAT_AT_DASHBOARD   D1_dashboard_v4.txt
   Mga bat na wala pa sa repo:
     holds-merge.bat, dashboard-merge.bat, master-calib.bat
   Mga bahagi ng Dashboard na kulang:
     Lot Monitoring table, On Hold Lots table, mga alert (Offline, Back
     online, New hold, New machine), macro version warning, Retire list
   Dapat mauna ang master-calib.bat (kailangan ng Master at Calibration
   sa Dashboard), tapos holds-merge, tapos dashboard-merge.

04_MONITORING_MACRO   (walang spec pa)
   MONITOR_MACRO.xlsm ay halos walang laman. Gumawa muna ng spec bago
   mag-code. Nakadepende ito sa mga bat ng Yugto 03.

05_POLISH   E1_sheet_design_v2.txt
   Toast, animation, Reduce motion, auto-fit. Huli ito. Walang
   mawawala kung hindi pa tapos ang iba.

==================================================
PAGKAKASUNOD NG MACRO TASKS (Rule 16 ng protocol)
==================================================
1. M2 Master Compare
2. M3 Master Repeatability
3. Calibration (mga bahagi ay susunod sa laman ng C1)
4. master-calib.bat
5. holds-merge.bat
6. dashboard-merge.bat at mga bahagi ng Dashboard
7. Spec at code ng Monitoring macro
8. Mga maliliit na kulang sa Yugto 00
9. Polish (Yugto 05)
Isang macro task kada sagot; hindi sisimulan ang susunod hanggang walang
"sige".

==================================================
BABALA
==================================================
- Batay ang status sa code comments at paghahanap ng pangalan sa repo.
  Hindi napatakbo ang Excel. I-verify sa totoong file bago i-code.
- Ang Master at Calibration spec ay hindi pa nasusubukan sa totoong PC.
