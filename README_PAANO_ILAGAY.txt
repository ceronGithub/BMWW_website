BMWW website - T01 update + T03 (A-lite) - v1
Branch: slider_lapping   (git clone -b slider_lapping https://github.com/ceronGithub/BMWW_website.git)

PAANO ILAGAY
  1. I-extract ang zip, buksan ang folder sa loob, at kopyahin ang LAMAN nito sa ibabaw ng repo folder (parehong directory hierarchy; papalitan ang mga file na may parehong pangalan).
  2. Walang file na buburahin. Bago: EndorsementCard.cs, ServerShift.cs, Dashboard\DashEndorsement.cs,
     Dashboard\EndorsementTab.xaml, Dashboard\EndorsementTab.xaml.cs
  3. Build: dotnet build Slider_lapping.sln  (o i-push sa slider_lapping para tumakbo ang GitHub Actions publish)

T01 (update): Trend at Master trend = 1 png kada row, may scroll bar (sa screen). Sa PDF / print, compact na 2 col (walang scroll).
T03 (A-lite): bagong tab na "Endorsement" sa Dashboard. Read-only. PRINT / EMAIL / Reports folder = pinakabagong PDF
              sa [Server path]\endorsement\. Walang bagong BAT. Shift times: [Server path]\settings\shift_times.json
              (isinusulat ng TDK-TPC sa Save ng Settings at sa pagbukas ng Endorsement tab).

HINDI PA NAPATUNAYAN ANG BUILD (walang dotnet sa pinagbuuan). Syntax ng lahat ng .cs at XAML ay na-check; kailangan pa ang test sa PC.

PAANO I-TEST
  1. TDK-TPC > Endorsement: Trend at Master trend, 1 png kada row; gumagana ang mouse wheel sa loob, at sa labas kapag nasa dulo na.
  2. Tingnan na may [Server path]\settings\shift_times.json.
  3. Dashboard > Endorsement: kapareho ng layout; PRINT / EMAIL ay gumagamit ng pinakabagong PDF.
  4. Create Report sa TDK-TPC: ang PDF ay compact pa rin (2 col, walang scroll).
