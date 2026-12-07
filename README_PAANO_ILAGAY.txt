BMWW website - Dashboard: PUTI ang lahat ng font sa content
Branch: slider_lapping
PAANO ILAGAY: kopyahin ang LAMAN ng folder sa ibabaw ng repo (parehong hierarchy). Palitan ang 2 file:
  Dashboard\DashPalette.xaml  (InkBrush = #FFFFFF, MutedBrush = #D5DCE6)
  Dashboard\DashTheme.cs      (parehong kulay sa Dark Console at Lot tracking, para hindi ibalik ng DashTheme.Apply)
Kailangan nang nailagay ang BMWW_dark_content.zip (DashPalette.xaml ay galing doon).
Ang InkBrush ang kulay ng lahat ng normal na teksto (table, card, title, input). Ang MutedBrush (labels, header ng table, caption) ay halos puti na rin
para may kaunting pagitan sa mata; kung gusto mong PURO puti na rin, palitan ang #D5DCE6 ng #FFFFFF.
Hindi ginalaw: sidebar (#C9D3E0), mga chart image (galing sa TDK-TPC), mga board ng Games.
HINDI PA NAPATUNAYAN ANG BUILD (walang dotnet sa pinagbuuan).
