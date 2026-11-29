FILE    : tools/local-launcher/README-LOCAL.txt
PURPOSE : paano gamitin ang local launcher (Task 5 at 9)
VERSION : v2 | 2026-11-29 | localhost na ang PANGUNAHING paraan ng pagbukas (hindi na opsyonal); iisang port at browser
VERSION : v1 | 2026-11-24 | bagong file (Batch F)

BAKIT (v2): ito ang PANGUNAHING paraan ng pagbukas ng BMWW. Iisang address (http://localhost:8765)
ang laging gamit, kaya pare-pareho ang naka-save na folder at settings ng browser. Sa double-click
(file://) hindi nagtatagal ang permission ng folder at magkaiba ang trato ng Chrome at Edge. Sa
localhost, puwedeng piliin ng Chrome/Edge ang "Allow on every visit", kaya hindi na magtatanong ulit.

HAKBANG
1. I-double-click ang start-bmww-local.bat (huwag isara ang itim na window habang gumagamit).
2. Magbubukas ang Chrome/Edge sa http://localhost:8765/index.html
3. Settings: piliin ulit ang BMWW, Server path at Data source (isang beses lang, dahil ibang
   "address" ang localhost kaysa sa double-click, kaya hindi dala ang dating napili).
4. Kapag nagtanong ang browser ng edit access, piliin ang "Allow on every visit" kung nandoon.
5. Sunod na bukas: dapat hindi na magtatanong. Kung nagtanong pa rin, sabihin mo kung ano ang
   eksaktong lumabas sa tanong.

PARA SA ARAW-ARAW: gumawa ng shortcut ng start-bmww-local.bat sa Desktop (right click > Send to > Desktop),
o ilagay sa Startup folder (Win+R > shell:startup). Laging iisang port (8765) at iisang browser
(Chrome o Edge). Huwag gamitin ang tools\desktop-shortcut (file:// ang binubuksan niyon, hindi localhost).

LIMITASYON (tapat)
- Hindi pa nasubukan sa totoong Windows at Chrome/Edge; hindi ko mapatakbo ang PowerShell dito.
- Kailangang Chrome/Edge na bago (Chrome 122 pataas ang may Allow on every visit).
- Ang port ay 8765; kapag napalitan, magbabago ang address at kailangang piliin ulit ang mga folder.
- 127.0.0.1 lang ang server (hindi abot ng ibang PC). Hindi naseserve ang tools at .git.
- Para sa ongoing-monitor: ilagay ang WebsiteUrl=http://localhost:8765/index.html sa ongoing-monitor-config.txt (tingnan ang README-ONGOING.txt).
