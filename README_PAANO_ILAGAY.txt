BMWW website - Dashboard DARK na ang LAMAN (hindi lang ang paligid)
Branch: slider_lapping   (git clone -b slider_lapping https://github.com/ceronGithub/BMWW_website.git)
Commit message: paano ba magiging dark yung laman?

PAANO ILAGAY
  1. I-extract ang zip, buksan ang folder sa loob, at kopyahin ang LAMAN nito sa ibabaw ng repo folder (parehong hierarchy).
  2. Walang file na buburahin.
     BAGO   : ThemePalette.xaml, Dashboard\DashPalette.xaml, Dashboard\DarkTitleBar.cs
     BINAGO : App.xaml, Theme.xaml, Dashboard\App.xaml, Dashboard\App.xaml.cs
     (kasama dito ang dark title bar / scrollbar / tooltip / CheckBox mula sa unang zip, kaya ito na lang ang ilagay)
  3. Build: dotnet build Slider_lapping.sln  (startup project = Dashboard)

BAKIT HINDI DARK DATI
  Ang DashTheme.cs ay nire-recolor ang mga brush ng Theme.xaml habang tumatakbo (binabago ang Color). Sa screenshot, light pa rin ang laman,
  kaya hindi tumatalab (malamang frozen ang mga brush, kaya nilalaktawan nang walang error). Hindi ko ito napatunayan dahil walang dotnet sa pinagbuuan.
  Bagong paraan: naka-bake na ang dark na kulay sa XAML mismo, kaya hindi na nakadepende sa pag-recolor.

ANO ANG BINAGO
  - Ang 22 palette brush (PlateBrush, PanelBrush, InkBrush, ... RowLineBrush) ay inilipat mula sa Theme.xaml papunta sa:
      ThemePalette.xaml        = ang DATING light na kulay (walang binago ang halaga) para sa TDK-TPC
      Dashboard\DashPalette.xaml = Dark Console na kulay (kapareho ng DarkColors sa DashTheme.cs) para sa Dashboard
  - App.xaml ng bawat app: ina-merge ang palette BAGO ang Theme.xaml. Walang ibang binago sa Theme.xaml (mga style, overlay, HeaderGradientBrush).
  - Hindi dapat magbago ang itsura ng TDK-TPC (light pa rin).

KUNG LIGHT PA RIN SA DASHBOARD
  Buksan ang %APPDATA%\Dashboard\dashboard.log at hanapin ang linyang may ERROR, at ipadala. Siguraduhin ding ang bagong build ang tumatakbo (ang title bar ay dapat dark sa Windows 10 20H1+ / 11).

HINDI GINALAW (sinadya): mga board ng Games, chart viewer / PDF / print ng Endorsement (puti dahil para sa print), MessageBox ng Windows.
HINDI PA NAPATUNAYAN ANG BUILD. Na-check lang na well-formed ang XAML at na may kahulugan ang lahat ng StaticResource brush sa light at dark palette.
PAANO I-TEST: (1) Dashboard: dark na dapat ang Endorsement, Lot tracking, Settings. (2) TDK-TPC: light pa rin at walang pagbabago.
