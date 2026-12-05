# Windows Defender false positive

Builds of `CanonScan.exe` have been flagged by Microsoft Defender as
`Trojan:MSIL/KillMBR.RDD!MTB` (observed ThreatID `2147904131`). The file is then
blocked or deleted.

This is a heuristic false positive on a small, unsigned .NET binary. The program
does not touch raw disks, boot records, partitions or firmware. It:

- reads the scanner through WIA (COM) and through Canon's TWAIN driver
- starts `TwainScan.exe`, a helper built from the same repository
- writes PNG files to a folder the user chose, using ordinary file streams
- keeps two small text logs (`scan.log`, `setup.log`)

## Submitting the report to Microsoft

Microsoft reviews these through the Microsoft Security Intelligence submission
portal:

1. Open <https://www.microsoft.com/en-us/wdsi/filesubmission>
2. Choose **Home customer** → **Submit a file**.
3. Upload the flagged `CanonScan.exe` from your build output
   (`C:\Tools\CanoScanButton\CanonScan.exe`).
4. Select **I believe this file is incorrectly detected (false positive)**.
5. Paste the text below, adjusting the hash for your build.

## Ready-to-paste report text

```
False positive: CanonScan.exe flagged as Trojan:MSIL/KillMBR.RDD!MTB

File: CanonScan.exe (32/64-bit .NET Framework WinForms utility)
Size: 37888 bytes
SHA-256: B16CE0577DB5E3B15EE57E83D45437F9CF93E3D795DB784A9A65252591CB0391
Built: 2025-12-05 (compiled locally with csc.exe from the .NET Framework)

What the program does:
- converts the four front-panel buttons of a Canon CanoScan LiDE 300 into a
  scan action and a settings dialog
- scans through the scanner's WIA driver (COM) at up to 600 dpi
- launches a companion helper (TwainScan.exe) that uses Canon's TWAIN driver
  for higher resolutions
- writes PNG image files to a user-selected folder
- writes a plain-text log next to the executable

It does not access raw disk devices, boot records, partitions, MBR/GPT data,
firmware or system files. Source code:
https://github.com/georgepkirby190-cpu/canoscan-lide300-button-scan

Please re-review this detection.
```

## Workarounds until it is reviewed

- Add the program folder to your antivirus exclusions, or
- Build the program yourself from source (`build.ps1` uses the C# compiler
  included with Windows), or
- Keep real-time protection off if that is your normal configuration.

Hashes change with every rebuild, so a report is only meaningful for the exact
binary you submit. If a later build is flagged again, submit that one too.
