# STATUS - CanoScan LiDE 300 button scan

_Updated: 2026-12-05. Target: Windows 10 Pro 22H2 x64, Canon CanoScan LiDE 300._

## Goal
Press a scanner button, get a PNG. Four buttons split into scan / settings, no Canon
application suite installed.

## Verified working
- Buttons registered: `STIProxyEvent\{6C0A3E51-4B2D-4C1A-9E7F-2A9D6C1B7E33}` ->
  `C:\Tools\CanoScanButton\CanonScan.exe /StiDevice:%1 /StiEvent:%2`
  (registry query, 2026-12-05).
- WIA 600 dpi scan OK: `scan_2026-12-05_17-13-08.png`, 4962x7014, 104,424,486 bytes
  (`scan.log` 17:13:38).
- TWAIN 1200 dpi full-glass scan OK: `scan_2026-12-05_19-59-45.png`, 295,814,635 bytes,
  converted from a 429,716,022-byte temp BMP (`scan.log` 20:02:00).
- Settings window opens from COPY / SEND (`scan.log` SETTINGS lines at 19:26 and 19:59).
- WIA and TWAIN both return the page as laid on the glass: test scans of the same
  page through both paths were 180° rotated, matching the user's bottom-to-buttons
  placement (2026-12-05).
- 180° rotation option added to both paths. End-to-end WIA 600 dpi test with
  `rotate=180` produced an upright PNG (`F:\Caches\Temp\opencode\e2e`, 20:15);
  TWAIN converter test on a 5104x7014 BMP also produced an upright PNG.
- Repo builds clean with `build.ps1`; deployed 2026-12-05 20:15.

## Built or installed
| Artifact | Version / build | Where |
| --- | --- | --- |
| CanonScan.exe | 38,912 bytes, built 2026-12-05 20:15 (adds `rotate`) | `C:\Tools\CanoScanButton` |
| TwainScan.exe | 13,312 bytes, built 2026-12-05 20:15 | same |
| settings.ini | 1200 dpi, color, full glass, `driver=auto`, `rotate=180`, output `B:\Scans` | same |
| ScanGear TWAIN | installed, 1200 / 2400 dpi available | system |

## Known issues / Open blockers
- None open. Orientation is handled by the `rotate=180` setting; it is a placement
  preference, not an image-conversion bug. A page aligned with the arrow on the glass
  (Canon's recommended placement) scans upright with `rotate=0`.

## Next step
1. Scan a page with the PDF button to confirm the deployed build and upright output;
   the settings window also exposes the "Rotate 180 deg" checkbox.

## Landmines
- Do not rebuild into `C:\Tools\CanoScanButton` while a scan is running; a 1200/2400 dpi
  scan can run for minutes and the exes are in use.
- 1200 dpi full glass: ~430 MB temp BMP, ~300 MB PNG, and a `*.png.zlib` temp during
  conversion. Leave free space and do not delete those files mid-scan.
- The Canon TWAIN data source is 32-bit, so `TwainScan.exe` is x86 and must stay next to
  `CanonScan.exe` in the same folder.
- `setup.ps1` backs up the existing proxy handlers to `registry-backup/` (gitignored)
  before replacing them; keep `-RestoreStiBackup` in mind when uninstalling.
- C# sources must stay ASCII: `csc.exe` reads them as the system code page when there
  is no BOM, so `°` and other non-ASCII literals get mangled.
