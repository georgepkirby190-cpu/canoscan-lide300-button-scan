# Builds CanonScan.exe (64-bit, WIA + GUI) and TwainScan.exe (32-bit, TWAIN).
# Uses the .NET Framework compiler that ships with Windows; no SDK needed.
param(
    [string]$OutDir = 'C:\Tools\CanoScanButton'
)

$ErrorActionPreference = 'Stop'
$srcDir = Join-Path $PSScriptRoot 'src'
$csc    = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$common = @('/nologo', '/optimize+')

if (-not (Test-Path $csc)) { throw "C# compiler not found at $csc" }
New-Item -ItemType Directory -Force -Path $OutDir | Out-Null

Write-Host 'Building CanonScan.exe (anycpu)...'
& $csc @common /target:winexe /platform:anycpu /out:"$OutDir\CanonScan.exe" `
    /reference:System.dll /reference:System.Drawing.dll /reference:System.Windows.Forms.dll `
    (Join-Path $srcDir 'CanonScan.cs') (Join-Path $srcDir 'BmpToPng.cs')
if ($LASTEXITCODE -ne 0) { throw "CanonScan build failed ($LASTEXITCODE)" }

Write-Host 'Building TwainScan.exe (x86)...'
& $csc @common /target:exe /platform:x86 /out:"$OutDir\TwainScan.exe" `
    /reference:System.dll /reference:System.Drawing.dll /reference:System.Windows.Forms.dll `
    (Join-Path $srcDir 'TwainScan.cs')
if ($LASTEXITCODE -ne 0) { throw "TwainScan build failed ($LASTEXITCODE)" }

Write-Host "Built: $OutDir\CanonScan.exe, $OutDir\TwainScan.exe"
