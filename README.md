# CanoScan LiDE 300 — one-press scanning

Press a button on the scanner, get a high-resolution PNG on disk. No Canon
application suite: the scanner's Windows driver does the work, and a small
settings program turns the front buttons into scan / open-settings actions.

| Button | Action |
| --- | --- |
| PDF (left) | Scan with current settings |
| AUTO SCAN (2nd left) | Scan with current settings |
| COPY (3rd left) | Open the settings window |
| SEND (right) | Open the settings window |

A small progress window shows the settings being used, then the saved filename
and size. Files are named `scan_YYYY-MM-DD_HH-mm-ss.png`.

## What gets installed

| Component | Size | Needed for | How |
| --- | --- | --- | --- |
| Canon WIA driver | ~1 MB | Device and **front-button events** | Automatic via Windows Update when you plug the scanner in |
| NAPS2 (MSI) | ~150 MB | Scan engine: drives the device and writes the PNG | You install it once |
| Canon ScanGear TWAIN | ~20 MB | 1200 / 2400 dpi only | `setup.bat` installs it from Canon's package, driver files only |
| .NET Framework 4.8 | part of Windows | Runs the settings program, compiles it | Preinstalled on Windows 10/11 |
| **CanonScan.exe** | ~100 KB | Button handler + settings GUI | Built by `setup.bat` |

No Canon applications are installed: no IJ Scan Utility, no Quick Menu, no
services, no autostart entries, nothing added to *Apps & features*.

High resolution needs Canon's TWAIN driver because the WIA driver caps at
**600 dpi**. If you never scan above 600, skip ScanGear entirely — you then have
only the automatic WIA driver plus this program.

## Quick start

1. Plug the scanner in and wait for Windows to finish installing it.
   Check *Device Manager → Imaging devices → CanoScan LiDE 300*.
2. Install **NAPS2 from the MSI**, not the Microsoft Store build:
   <https://github.com/cyanfish/naps2/releases> → `naps2-<version>-win-x64.msi`
   (the Store/MSIX build has no stable console path).
3. Download this repo and **double-click `setup.bat`**.
   It asks for Administrator rights, shows what it found, and offers a menu:
   install with defaults, install with custom paths, or uninstall.
   If ScanGear is missing it offers to download and install the 1200/2400 dpi
   driver from Canon (~59 MB, one time).
4. Put a page on the glass, close the lid, press **PDF**.

## Setup from the command line

`setup.bat` forwards every parameter to `setup.ps1`:

```bat
setup.bat -Install -Quiet
setup.bat -Install -ToolDir "D:\Apps\CanonScan" -ScanDir "D:\Scans" -Dpi 1200
setup.bat -Install -WithScanGear -ScanGearPackage C:\downloads\lide300.exe
setup.bat -Uninstall
setup.bat -Uninstall -RemoveScanGear -RemoveToolDir -Quiet
```

| Parameter | Default | Meaning |
| --- | --- | --- |
| `-Install` / `-Uninstall` | menu | Action; omit both for the interactive menu |
| `-ToolDir` | `C:\Tools\CanoScanButton` | Where the program and `settings.ini` live |
| `-ScanDir` | `Pictures\Scans` | Where PNGs are written (existing settings are kept unless `-Force`) |
| `-DeviceName` | auto-detect | WIA device name |
| `-Naps2Path` | `C:\Program Files\NAPS2\NAPS2.Console.exe` | Scan engine |
| `-Dpi` | `600` | Default resolution for a new settings file |
| `-Color` | `color` | `color`, `gray` or `bw` |
| `-PageSize` | `a4` | `a4`, `letter`, `a5` or `full` (whole glass) |
| `-WithScanGear` / `-SkipScanGear` | ask | Install the high-resolution TWAIN driver, or explicitly skip it |
| `-ScanGearPackage` | download | Path to Canon's `sc68-win-lide300-*.exe` or an extracted copy |
| `-Force` | off | Overwrite an existing `settings.ini` |
| `-NoShortcuts` | off | Do not create Start Menu / desktop shortcuts |
| `-Quiet` | off | No prompts (scripted installs) |
| `-RemoveScanGear` | off | Also remove the TWAIN driver on uninstall |
| `-RemoveToolDir` | off | Also delete the program folder on uninstall |
| `-RestoreStiBackup` | off | Restore the previous button handlers from `registry-backup\` |
| `-LogFile` | `setup.log` next to the script | Install log |

Every run appends a timestamped log; it is written even when the installer fails.

## Settings

Start Menu **CanoScan LiDE 300 Settings**, the desktop shortcut, or the COPY /
SEND buttons open a small window with resolution, colour, page size, output
folder and an optional "open each scan in Krita" toggle. **Scan now** tests the
current settings without using the scanner buttons.

Settings are stored in `settings.ini` and re-read on every press.

## Resolution, honestly

The WIA driver exposes **50–600 dpi**; anything higher is silently clamped. Above
600 dpi the program switches to TWAIN (ScanGear) automatically, so the "Auto"
scan engine setting does the right thing:

| Setting | Driver used | Pixels (A4) | PNG size | Time |
| --- | --- | --- | --- | --- |
| 600 dpi | WIA | 4960 × 7014 | 65–80 MB | ~35 s |
| 1200 dpi | TWAIN | 9920 × 14028 | ~300 MB | ~3 min |
| 2400 dpi | TWAIN | 19840 × 28056 | ~1–1.5 GB | ~10 min (estimate) |

Scans are the full sheet, uncropped, so post-processing (Krita) gets the whole
frame. The scan timeout scales with resolution so long scans are not cut short.

## How the buttons work

Canon's driver registers four push-button events (`PushButtonPushed1..4`) under

```
HKLM\SYSTEM\CurrentControlSet\Control\Class\{6bdd1fc6-810f-11d0-bec7-08002be2092f}\0001\Events
```

pointing at `LaunchApplications = IJ Scan Utility`, an app that is not installed.
Windows therefore forwards each press to its registered STI *proxy* handler.
NAPS2 installs itself there; `setup.bat` replaces it with `CanonScan.exe`.

The handler receives `/StiDevice:<id> /StiEvent:<event GUID>`, maps the GUID to
"scan" or "settings", and for a scan runs NAPS2's console with the stored
settings. Everything is logged to `scan.log` next to the program.

## Troubleshooting

- **Buttons do nothing.** Re-run `setup.bat` (a NAPS2 update can re-register
  itself as the button handler). `setup.log` and `scan.log` show what happened.
- **"Scan failed".** The scanner is likely held by another program (an open NAPS2
  window, for example). Close it and press again; hung scans are killed
  automatically.
- **Install says NAPS2 is missing.** Install the MSI and re-run, or pass
  `-AllowMissingNaps2` and install it later.
- **Canon's own wizard was used instead of this repo.** It requires the Print
  Spooler and force-installs IJ Scan Utility (85 MB). `setup.bat` needs neither.
- **Two windows during high-resolution scans.** ScanGear draws its own progress
  indicator. Known issue; the fix is to suppress the data source UI when the
  scan engine becomes native.

## Uninstall

```bat
setup.bat -Uninstall
```

Interactive mode asks whether to also remove ScanGear, delete the program
folder, and restore the previous button handlers. Everything the installer
touched is listed in `setup.log`.

## Notes

- Tested on Windows 10 Pro 22H2 x64, driver 20.11.0.898, NAPS2 8.6.1.
- The button mechanism needs a driver that registers STI push-button events;
  other Canon LiDE models may work unchanged.
- The settings program is compiled with the C# compiler that ships with
  Windows — no SDK, Python or build tools required.

## License

Public domain — [The Unlicense](https://unlicense.org). Do whatever you like with it; no attribution required.
