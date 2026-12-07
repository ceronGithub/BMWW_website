BMWW website - Dashboard DARK THEME (buong dashboard)
Branch: slider_lapping   (git clone -b slider_lapping https://github.com/ceronGithub/BMWW_website.git)
Commit message: gusto ko gawing dark theme yung buong dashboard.

PAANO ILAGAY
  1. I-extract ang zip, buksan ang folder sa loob, at kopyahin ang LAMAN nito sa ibabaw ng repo folder (parehong hierarchy).
  2. Walang file na buburahin. Bago: Dashboard\DarkTitleBar.cs. Binago: Dashboard\App.xaml, Dashboard\App.xaml.cs.
  3. Build: dotnet build Slider_lapping.sln  (startup project = Dashboard)

ANO ANG NA-DARK (ang mga light pa rin dati)
  - Title bar ng lahat ng window (Main, Settings, Games, dialogs): Windows 10 20H1+ / Windows 11. Sa mas luma, mananatiling light (walang error).
  - Scrollbar ng lahat ng ScrollViewer at table: manipis at madilim.
  - ToolTip: madilim.
  - CheckBox sa Settings (Show the Games button): malinaw na ang teksto at madilim ang kahon.
  Ang mga kulay ng panels, tables, cards, tabs, inputs ay dark na dati pa (DashTheme.cs), hindi ginalaw.

HINDI GINALAW (sinadya)
  - Theme.xaml at ang look ng TDK-TPC (Dashboard lang ang apektado).
  - Mga board ng Games (Dama, Chess, Tic-Tac-Toe, Memory, Minesweeper): light squares/cards ang disenyo ng laro.
  - Chart viewer ng Endorsement (puting background ng chart image) at ang PDF/print ng Endorsement: puti dahil para sa print/email.
  - Mga MessageBox ng Windows: sistema ang may-ari, hindi mako-kulayan ng app.

HINDI PA NAPATUNAYAN ANG BUILD (walang dotnet sa pinagbuuan). Na-check na well-formed ang XAML; kailangan pa ang test sa PC.
PAANO I-TEST: buksan ang Dashboard > tingnan ang title bar, mag-scroll sa Lot tracking table, mag-hover sa may tooltip, buksan ang Settings (CheckBox).
