# Builds CanonScan.exe with the .NET Framework compiler (no SDK needed).
param(
    [string]$OutDir = 'C:\Tools\CanoScanButton'
)

$ErrorActionPreference = 'Stop'
$src  = Join-Path $PSScriptRoot 'src\CanonScan.cs'
$csc  = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe'

if (-not (Test-Path $csc)) { throw "C# compiler not found at $csc" }
New-Item -ItemType Directory -Force -Path $OutDir | Out-Null

& $csc /nologo /target:winexe /optimize+ /platform:anycpu `
    /out:"$OutDir\CanonScan.exe" `
    /reference:System.dll /reference:System.Drawing.dll /reference:System.Windows.Forms.dll `
    "$src"

if ($LASTEXITCODE -ne 0) { throw "Build failed with exit code $LASTEXITCODE" }
Write-Host "Built: $OutDir\CanonScan.exe"
