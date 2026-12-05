# CanoScan LiDE 300 — one-press scanning

Turn the four buttons on a Canon CanoScan LiDE 300 into a scan button and a
settings button. Press one, get a high-resolution PNG. No Canon application
suite, no third-party scanner program.

| Button | Action |
| --- | --- |
| PDF (left) | Scan with the current settings |
| AUTO SCAN (2nd from left) | Scan with the current settings |
| COPY (3rd from left) | Open the settings window |
| SEND (right) | Open the settings window |

A small window shows the chosen settings, then the saved file and its size.
Files are named `scan_YYYY-MM-DD_HH-mm-ss.png`.

## Requirements

- Windows 10 or 11, 64-bit
- Canon CanoScan LiDE 300 connected by USB
- Canon's WIA scanner driver — normally installed automatically by Windows Update
- .NET Framework 4.x — part of Windows, nothing to install or download
- Optional: Canon ScanGear (TWAIN) for scans above 600 dpi

| Component | Size | Needed for |
| --- | --- | --- |
| Canon WIA driver | ~1 MB | The device itself and its button events |
| Canon ScanGear | ~20 MB | 1200 / 2400 dpi (the WIA driver stops at 600) |
| This program | ~150 KB | Button handling and the settings window |

Nothing else is installed. No services, no startup entries, no third-party
scanner software. ScanGear is installed from Canon's own package as driver
files only — the setup does not install IJ Scan Utility or any Canon program.

## Install

1. **Plug in the scanner** and wait for Windows to finish installing it.
   Check *Device Manager → Imaging devices → CanoScan LiDE 300*. If it is
   missing, run Windows Update → *Optional updates*, or install Canon's scanner
   driver from Canon's support site (driver only; the applications are not
   needed).

2. **Get this project**: `git clone <repo-url>` or download the ZIP and extract it.

3. **Double-click `setup.bat`.** It asks for Administrator rights, shows what it
   detected, and offers a menu:

   ```
   1) Install or repair (defaults)
   2) Install with custom paths / settings
   3) Uninstall
   4) Exit
   ```

   Choose 1. It builds the program, registers the button handler, and creates a
   Start Menu / desktop shortcut.

4. **High-resolution scans (optional).** If ScanGear is not installed, the setup
   offers to add it: it downloads Canon's driver package once and installs only
   the TWAIN part, with no wizards, no Canon applications, and no Print Spooler
   requirement. Answer *yes* if you want 1200 or 2400 dpi; answer *no* to stay at
   600 dpi with nothing but Windows' own driver.

5. **Test it.** Put a page on the glass, close the lid, press **PDF**.

### Command line

`setup.bat` passes parameters to `setup.ps1`:

```bat
setup.bat -Install -Quiet
setup.bat -Install -ToolDir "D:\Apps\CanonScan" -ScanDir "D:\Scans" -Dpi 1200
setup.bat -Install -Rotate180
setup.bat -Install -SkipScanGear
setup.bat -Uninstall -RemoveScanGear -RemoveToolDir -Quiet
```

| Parameter | Default | Meaning |
| --- | --- | --- |
| `-Install` / `-Uninstall` | menu | Action; omit both for the interactive menu |
| `-ToolDir` | `C:\Tools\CanoScanButton` | Where the program and `settings.ini` live |
| `-ScanDir` | `Pictures\Scans` | Where PNGs are written |
| `-DeviceName` | detected | Scanner name, if detection picks the wrong device |
| `-Dpi` | `600` | Resolution for a new settings file |
| `-Color` | `color` | `color`, `gray` or `bw` |
| `-PageSize` | `a4` | `a4`, `letter`, `a5` or `full` (whole glass) |
| `-Rotate180` | off | Rotate new scans 180° (for pages placed bottom-to-front) |
| `-WithScanGear` / `-SkipScanGear` | ask | Install the high-resolution driver, or explicitly skip it |
| `-ScanGearPackage` | download | Path to Canon's `sc68-win-lide300-*.exe` |
| `-Force` | off | Overwrite an existing `settings.ini` |
| `-NoShortcuts` | off | Do not create shortcuts |
| `-Quiet` | off | No prompts (scripted installs) |
| `-RemoveScanGear` | off | Also remove ScanGear when uninstalling |
| `-RemoveToolDir` | off | Also delete the program folder when uninstalling |
| `-RestoreStiBackup` | off | Restore the previous button handlers |
| `-LogFile` | `setup.log` next to the script | Install log |

Every run writes a timestamped log, including failures.

## Uninstall

```bat
setup.bat -Uninstall
```

Interactive uninstall asks whether to also remove ScanGear, delete the program
folder, and restore the button handlers that existed before installation. Your
`settings.ini` and scans are kept unless you choose to delete the folder.

Manual removal is equally simple: delete `C:\Tools\CanoScanButton`, the Start
Menu shortcut and the desktop shortcut, then run the command above if you also
installed ScanGear.

## Settings

Open **CanoScan LiDE 300 Settings** from the Start Menu, the desktop shortcut, or
by pressing **COPY** / **SEND**. The window offers resolution, colour mode, page
size, output folder, an option to open each scan in an external editor
(auto-detected where possible), and **Rotate 180°**. **Scan now** tests the
settings without using the scanner buttons.

**Rotate 180°** is for pages placed with their bottom edge at the scanner's
button side. Aligning an upper corner of the page with the arrow (alignment
mark) on the glass, as in Canon's manual, produces an upright scan without
rotation.

Settings are stored in `settings.ini` and re-read on every press.

## Notes and troubleshooting

- **The scan is upside down.** The image matches the page as placed on the
  glass. Align an upper corner of the page with the arrow (alignment mark) on
  the glass, or tick **Rotate 180°** in Settings if you prefer to place the
  bottom edge at the buttons.
- **A button does nothing.** Run `setup.bat` again (repair). The logs
  (`setup.log` and `scan.log` in the program folder) record every press.
- **"Scan failed — the scanner is busy".** Another program is using the scanner.
  Close it and press again.
- **Buttons still open the old scanner software.** A repair removes handlers
  that point at other applications.
- **Very large scans.** Above roughly 1200 dpi, expect minutes per page and
  files in the hundreds of megabytes; 2400 dpi is the scanner's optical limit.
  During a high-resolution scan a temporary BMP (about the same size as the raw
  image, ~1.7 GB at 2400 dpi) is written next to the PNG and deleted when
  conversion finishes, so keep that much free space on the output drive.
- **Antivirus flags the program.** Small unsigned .NET utilities sometimes trip
  generic heuristics. Windows Defender has reported `CanonScan.exe` as
  `Trojan:MSIL/KillMBR.RDD!MTB`; the program only scans, writes image files and
  launches its own helper. If this happens, add an exclusion for the program
  folder, or submit the file to your antivirus vendor as a false positive.
  A ready-made report is in
  [docs/defender-false-positive.md](docs/defender-false-positive.md).
- **What a failure means.** A failed scan shows a short reason and a suggested
  fix, with a **Details** button containing the raw error text. The same text is
  written to `scan.log`.
- **Do not use Canon's full software installer unless you want its applications.**
  It requires the Print Spooler and installs IJ Scan Utility (about 85 MB).
  `setup.bat` needs neither.

Resolution and file size, measured on a typical page:

| Setting | Pixels (A4) | PNG size | Time |
| --- | --- | --- | --- |
| 600 dpi | 4962 × 7014 | 65–80 MB | ~35 s |
| 1200 dpi | 9924 × 14028 | 170–300 MB | ~2 min |
| 2400 dpi | 19848 × 28056 | ~630 MB | ~12 min |

The 2400 dpi figure includes writing and converting a 1.67 GB temporary BMP;
the scan itself takes about 8 minutes on this machine.

## Technical overview

- **Buttons.** Canon's driver registers four push-button events
  (`PushButtonPushed1..4`) under
  `HKLM\SYSTEM\CurrentControlSet\Control\Class\{6bdd1fc6-...}\<instance>\Events`.
  Windows forwards each press to its STI proxy handler. Setup replaces the
  handler with `CanonScan.exe`, which receives the event GUID and decides
  between "scan" and "open settings".
- **600 dpi and below** uses the WIA driver directly from the 64-bit program
  (COM, no helper process).
- **Above 600 dpi** the program starts `TwainScan.exe`, a small 32-bit helper
  that drives Canon ScanGear through TWAIN. ScanGear writes the image itself as
  a BMP; the 64-bit program converts it to PNG and deletes the temporary file.
  The 32-bit helper exists because Canon's TWAIN data source is 32-bit, and it
  lets the driver stream large scans to disk instead of holding them in memory.
- **Driver choice** is automatic: WIA up to 600 dpi, TWAIN above. It can be
  forced in Settings.
- **Layout:** `src/CanonScan.cs` (settings window, WIA, button handling),
  `src/TwainScan.cs` (TWAIN helper), `build.ps1`, `setup.bat`, `setup.ps1`.

Tested on Windows 10 Pro 22H2 x64 with Canon driver 20.11.0.898.

## License

This is free and unencumbered software released into the public domain.
See [LICENSE](LICENSE) for the full text (The Unlicense).
