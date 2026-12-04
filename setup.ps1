# CanoScan LiDE 300 - one-press scanning setup
#
# Installs the button handler, settings, shortcuts and (optionally) the Canon
# ScanGear TWAIN driver needed for 1200/2400 dpi. Can also uninstall.
# Normally launched by setup.bat; run that instead of this file.
#
# Examples:
#   setup.bat                                              (menu)
#   setup.bat -Install -Quiet
#   setup.bat -Install -ToolDir "D:\Apps\CanonScan" -ScanDir "D:\Scans" -Dpi 1200
#   setup.bat -Install -WithScanGear -ScanGearPackage C:\downloads\lide300.exe
#   setup.bat -Uninstall
#   setup.bat -Uninstall -RemoveScanGear -RemoveToolDir -Quiet

[CmdletBinding()]
param(
    [switch]$Install,
    [switch]$Uninstall,

    [string]$ToolDir = 'C:\Tools\CanoScanButton',
    [string]$ScanDir,
    [string]$DeviceName,
    [string]$Naps2Path = 'C:\Program Files\NAPS2\NAPS2.Console.exe',

    [int]$Dpi = 600,
    [ValidateSet('color', 'gray', 'bw')][string]$Color = 'color',
    [ValidateSet('a4', 'letter', 'a5', 'full')][string]$PageSize = 'a4',

    [string]$ScanGearPackage,
    [switch]$WithScanGear,
    [switch]$SkipScanGear,
    [switch]$AllowMissingNaps2,

    [switch]$Force,
    [switch]$NoShortcuts,
    [switch]$Quiet,

    [switch]$RemoveScanGear,
    [switch]$RemoveToolDir,
    [switch]$RestoreStiBackup,

    [string]$LogFile
)

$ErrorActionPreference = 'Stop'
$script:AppGuid = '{6C0A3E51-4B2D-4C1A-9E7F-2A9D6C1B7E33}'
$script:ProxyKey = 'HKLM:\SYSTEM\CurrentControlSet\Control\StillImage\Events\STIProxyEvent'
$script:Changed = $false

# Which uninstall switches the caller actually passed (functions see their own
# $PSBoundParameters, so capture this once at script scope).
$script:GivenRemoveSG = $PSBoundParameters.ContainsKey('RemoveScanGear')
$script:GivenRemoveDir = $PSBoundParameters.ContainsKey('RemoveToolDir')
$script:GivenRestore = $PSBoundParameters.ContainsKey('RestoreStiBackup')

# ---------------------------------------------------------------- logging ----
if (-not $LogFile) { $LogFile = Join-Path $PSScriptRoot 'setup.log' }
try {
    New-Item -ItemType Directory -Force -Path (Split-Path -Parent $LogFile) -ErrorAction SilentlyContinue | Out-Null
    Add-Content -Path $LogFile -Value '' -ErrorAction Stop
}
catch {
    $LogFile = Join-Path $env:ProgramData 'CanoScanButton\setup.log'
    New-Item -ItemType Directory -Force -Path (Split-Path -Parent $LogFile) | Out-Null
    Add-Content -Path $LogFile -Value ''
}
$script:LogFile = $LogFile

function Write-Log {
    param(
        [Parameter(Mandatory)][string]$Message,
        [ValidateSet('INFO', 'OK', 'WARN', 'ERROR')][string]$Level = 'INFO'
    )
    $line = '{0} [{1,-5}] {2}' -f (Get-Date -Format 'yyyy-MM-dd HH:mm:ss'), $Level, $Message
    $colour = @{ INFO = 'Gray'; OK = 'Green'; WARN = 'Yellow'; ERROR = 'Red' }[$Level]
    Write-Host $line -ForegroundColor $colour
    try { Add-Content -Path $script:LogFile -Value $line -Encoding UTF8 } catch { }
}

function Write-Section([string]$Title) {
    $bar = '-' * 66
    Write-Host ''
    Write-Host $bar -ForegroundColor DarkGray
    Write-Host " $Title" -ForegroundColor White
    Write-Host $bar -ForegroundColor DarkGray
    Add-Content -Path $script:LogFile -Value "$bar`n $Title`n$bar" -Encoding UTF8
}

function Test-Admin {
    $id = [Security.Principal.WindowsIdentity]::GetCurrent()
    (New-Object Security.Principal.WindowsPrincipal($id)).IsInRole(
        [Security.Principal.WindowsBuiltInRole]::Administrator)
}

function Read-YesNo([string]$Question, [bool]$Default = $false) {
    $hint = if ($Default) { '[Y/n]' } else { '[y/N]' }
    $answer = Read-Host "$Question $hint"
    if ([string]::IsNullOrWhiteSpace($answer)) { return $Default }
    return $answer.Trim().ToLowerInvariant().StartsWith('y')
}

# ------------------------------------------------------------- inspection ----
function Get-ScannerName {
    try {
        $dm = New-Object -ComObject WIA.DeviceManager
        $d = $dm.DeviceInfos | Where-Object { $_.Properties.Item('Name').Value -like '*CanoScan*' } |
            Select-Object -First 1
        if (-not $d) { $d = $dm.DeviceInfos | Select-Object -First 1 }
        if ($d) { return [string]$d.Properties.Item('Name').Value }
    }
    catch { }
    return $null
}

function Test-ScanGear {
    Test-Path (Join-Path $env:windir 'twain_32\SG20\CNQ1913D.ds')
}

function Test-ButtonHandler {
    Test-Path (Join-Path $script:ProxyKey $script:AppGuid)
}

# ------------------------------------------------------------------ build ----
function Build-Tool {
    $exe = Join-Path $ToolDir 'CanonScan.exe'
    $running = Get-Process CanonScan -ErrorAction SilentlyContinue
    if ($running) {
        Write-Log "Closing $($running.Count) running CanonScan window(s) so the exe can be replaced." WARN
        $running | Stop-Process -Force -ErrorAction SilentlyContinue
        Start-Sleep -Milliseconds 700
    }

    $buildScript = Join-Path $PSScriptRoot 'build.ps1'
    if (Test-Path $buildScript) {
        Write-Log "Building from source into $ToolDir"
        & $buildScript -OutDir $ToolDir | ForEach-Object { Write-Log "  $_" }
    }
    else {
        $src = Get-ChildItem $PSScriptRoot -Recurse -Filter 'CanonScan.cs' -ErrorAction SilentlyContinue |
            Select-Object -First 1
        if (-not $src) { throw "CanonScan.cs not found next to setup.ps1 and no prebuilt exe at $exe" }
        $csc = Join-Path $env:windir 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
        if (-not (Test-Path $csc)) { throw 'C# compiler not found (.NET Framework 4.x is required).' }
        New-Item -ItemType Directory -Force -Path $ToolDir | Out-Null
        Write-Log "Compiling $($src.FullName)"
        & $csc /nologo /target:winexe /optimize+ /platform:anycpu /out:"$exe" `
            /reference:System.dll /reference:System.Drawing.dll /reference:System.Windows.Forms.dll `
            "$($src.FullName)" | ForEach-Object { Write-Log "  $_" }
        if ($LASTEXITCODE -ne 0) { throw "Compilation failed (exit $LASTEXITCODE)" }
    }

    if (-not (Test-Path $exe)) { throw "Build did not produce $exe" }
    Write-Log "Built $exe" OK
}

# --------------------------------------------------------------- settings ----
function Write-SettingsFile {
    $ini = Join-Path $ToolDir 'settings.ini'
    if ((Test-Path $ini) -and -not $Force) {
        Write-Log "Keeping existing settings: $ini" INFO
        return
    }

    $out = if ($ScanDir) { $ScanDir } else { Join-Path ([Environment]::GetFolderPath('MyPictures')) 'Scans' }
    $dev = if ($DeviceName) { $DeviceName } else { 'CanoScan LiDE 300' }
    $lines = @(
        '# CanonScan button-scan settings'
        '[scan]'
        "dpi=$Dpi"
        "color=$Color"
        "pagesize=$PageSize"
        'driver=auto'
        "output=$out"
        'openkrita=0'
        "device=$dev"
        "naps2=$Naps2Path"
        'krita='
    )
    New-Item -ItemType Directory -Force -Path $ToolDir | Out-Null
    $lines | Set-Content -Path $ini -Encoding UTF8
    Write-Log "Wrote $ini (dpi=$Dpi, size=$PageSize, output=$out)" OK
}

# ------------------------------------------------------------------ STI ------
function Register-ButtonHandler {
    $backupDir = Join-Path $PSScriptRoot 'registry-backup'
    New-Item -ItemType Directory -Force -Path $backupDir | Out-Null
    $stamp = Get-Date -Format 'yyyyMMdd-HHmmss'
    $backup = Join-Path $backupDir "STIProxyEvent-$stamp.reg"
    reg export 'HKLM\SYSTEM\CurrentControlSet\Control\StillImage\Events\STIProxyEvent' $backup /y 2>$null | Out-Null
    if (Test-Path $backup) { Write-Log "Backed up existing button handlers: $backup" }

    # Remove handlers that would launch NAPS2's window on a button press.
    Get-ChildItem $script:ProxyKey -ErrorAction SilentlyContinue |
        Where-Object { $_.PSChildName -like '{*}' } | ForEach-Object {
            $cmd = (Get-ItemProperty $_.PSPath -ErrorAction SilentlyContinue).Cmdline
            if ($cmd -and $cmd -match 'NAPS2') {
                Remove-Item $_.PSPath -Recurse -Force
                Write-Log "Removed conflicting handler: $cmd" WARN
            }
        }

    $exe = Join-Path $ToolDir 'CanonScan.exe'
    $key = Join-Path $script:ProxyKey $script:AppGuid
    New-Item -Path $key -Force | Out-Null
    Set-ItemProperty -Path $key -Name 'Cmdline' -Value "`"$exe`" /StiDevice:%1 /StiEvent:%2"
    Set-ItemProperty -Path $key -Name 'Name' -Value 'CanonScan'
    Set-ItemProperty -Path $key -Name 'Desc' -Value 'Scan to PNG with CanonScan'
    Set-ItemProperty -Path $key -Name 'Icon' -Value "$exe,0"
    Write-Log "Registered button handler -> $exe" OK
}

function Unregister-ButtonHandler {
    $key = Join-Path $script:ProxyKey $script:AppGuid
    if (Test-Path $key) {
        Remove-Item $key -Recurse -Force
        Write-Log 'Removed button handler registration.' OK
    }
    else {
        Write-Log 'Button handler was not registered; nothing to remove.'
    }
}

# ------------------------------------------------------------- shortcuts -----
function New-Shortcuts {
    $exe = Join-Path $ToolDir 'CanonScan.exe'
    $wsh = New-Object -ComObject WScript.Shell
    $targets = @(
        (Join-Path $env:ProgramData 'Microsoft\Windows\Start Menu\Programs\CanoScan LiDE 300 Settings.lnk'),
        (Join-Path ([Environment]::GetFolderPath('CommonDesktopDirectory')) 'CanoScan Scan Settings.lnk')
    )
    foreach ($lnkPath in $targets) {
        $lnk = $wsh.CreateShortcut($lnkPath)
        $lnk.TargetPath = $exe
        $lnk.WorkingDirectory = $ToolDir
        $lnk.Description = 'CanoScan LiDE 300 one-press scan settings'
        $lnk.IconLocation = "$exe,0"
        $lnk.Save()
    }
    Write-Log 'Created Start Menu and desktop shortcuts.' OK
}

function Remove-Shortcuts {
    $targets = @(
        (Join-Path $env:ProgramData 'Microsoft\Windows\Start Menu\Programs\CanoScan LiDE 300 Settings.lnk'),
        (Join-Path ([Environment]::GetFolderPath('CommonDesktopDirectory')) 'CanoScan Scan Settings.lnk')
    )
    foreach ($lnk in $targets) {
        if (Test-Path $lnk) { Remove-Item $lnk -Force; Write-Log "Removed shortcut: $lnk" }
    }
}

# -------------------------------------------------------------- ScanGear -----
function Get-CanonPackage {
    $url = 'https://pdisp01.c-wss.com/gdl/WWUFORedirectTarget.do?id=MDEwMDAwOTYzNjAy&cmp=ACB&lang=EN'
    $dest = Join-Path $env:TEMP 'lide300-driver.exe'
    Write-Log 'Downloading Canon scanner driver package (~59 MB)...'
    $old = $ProgressPreference
    $ProgressPreference = 'SilentlyContinue'
    try {
        Invoke-WebRequest -Uri $url -OutFile $dest -UseBasicParsing -MaximumRedirection 5
        $size = (Get-Item $dest).Length
        if ($size -lt 40MB) { throw "download too small ($size bytes)" }
        Write-Log "Downloaded $dest ($([math]::Round($size/1MB,1)) MB)" OK
        return $dest
    }
    catch {
        Write-Log "Download failed: $($_.Exception.Message)" ERROR
        Write-Log 'Download it manually and pass -ScanGearPackage <path>:' ERROR
        Write-Log '  https://www.canon-europe.com/support/consumer/products/scanners/canoscan/lide-series/canoscan-lide-300.html' ERROR
        return $null
    }
    finally { $ProgressPreference = $old }
}

function Find-PackageNear {
    if (-not (Test-Path $PSScriptRoot)) { return $null }
    Get-ChildItem $PSScriptRoot -Filter 'sc68-win-lide300*.exe' -File -ErrorAction SilentlyContinue |
        Select-Object -First 1 -ExpandProperty FullName
}

function Install-ScanGear {
    param([Parameter(Mandatory)][string]$Package)

    if (Test-ScanGear) { Write-Log 'ScanGear already installed.' OK; return $true }

    $work = Join-Path $env:TEMP 'lide300-scangear'
    try {
        if (Test-Path $Package -PathType Container) {
            $root = $Package
        }
        else {
            if (-not (Test-Path $Package)) { throw "Package not found: $Package" }
            Remove-Item $work -Recurse -Force -ErrorAction SilentlyContinue
            New-Item -ItemType Directory -Force -Path $work | Out-Null
            Write-Log "Extracting $Package"
            & (Join-Path $env:windir 'System32\tar.exe') -xf $Package -C $work
            if ($LASTEXITCODE -ne 0) { throw "tar failed ($LASTEXITCODE)" }
            $root = Get-ChildItem $work -Directory |
                Where-Object { Test-Path (Join-Path $_.FullName 'SCNUTIL\Twain\TWAIN01.cab') } |
                Select-Object -First 1 -ExpandProperty FullName
            if (-not $root) { throw 'SCNUTIL\Twain not found in the package' }
        }

        $twain = Join-Path $root 'SCNUTIL\Twain'
        foreach ($cab in 'TWAIN01.cab', 'TWAIN02.cab') {
            if (-not (Test-Path (Join-Path $twain $cab))) { throw "Missing $cab" }
        }

        $cab1 = Join-Path $work 'cab1'
        $cab2 = Join-Path $work 'cab2'
        Remove-Item $cab1, $cab2 -Recurse -Force -ErrorAction SilentlyContinue
        New-Item -ItemType Directory -Force -Path $cab1, $cab2 | Out-Null
        $expand = Join-Path $env:windir 'System32\expand.exe'
        & $expand (Join-Path $twain 'TWAIN01.cab') -F:* $cab1 | Out-Null
        & $expand (Join-Path $twain 'TWAIN02.cab') -F:* $cab2 | Out-Null
        if ($LASTEXITCODE -ne 0) { throw 'expand failed' }

        $sg = Join-Path $env:windir 'twain_32\SG20'
        $sgModel = Join-Path $sg 'LiDE 300'
        New-Item -ItemType Directory -Force -Path $sg, $sgModel | Out-Null

        Copy-Item (Join-Path $cab1 '*') $sg -Force
        Copy-Item (Join-Path $twain 'SETUP01.ini') $sg -Force
        Copy-Item (Join-Path $cab2 'CISDS.ds') (Join-Path $sg 'CNQ1913D.ds') -Force
        foreach ($f in 'CNQ_FFFH.DAT', 'CNQ_537M.DAT', 'CNQ_537P.DAT', 'CNQ_537R.DAT', 'CNQ_537T.DAT', 'CNQ_537U.DAT') {
            Copy-Item (Join-Path $cab2 $f) $sgModel -Force
        }
        Copy-Item (Join-Path $twain 'SETUP02.ini') $sgModel -Force
        foreach ($f in 'CNQ_EXL.dll', 'CNHMCA.dll', 'CNQ1913D.TBL', 'CNQ_537N.DAT') {
            Copy-Item (Join-Path $cab2 $f) (Join-Path $env:windir 'SysWOW64') -Force
        }

        $sgKey = 'HKLM:\SOFTWARE\WOW6432Node\Canon\ScanGear\SG20'
        New-Item -Path $sgKey -Force | Out-Null
        Set-ItemProperty $sgKey 'Manufacturer' 'Canon Inc.'
        Set-ItemProperty $sgKey 'ProductFamily' 'TWAIN Scanners'
        Set-ItemProperty $sgKey 'DriverDate' ' 08 2017'
        Set-ItemProperty $sgKey 'DriverVersion' '20.0.40.9'
        Set-ItemProperty $sgKey 'InstallDirectory' "$env:windir\TWAIN_32\SG20\"

        $mdlKey = 'HKLM:\SOFTWARE\WOW6432Node\Canon\ScanGear\Devices\LiDE 300'
        New-Item -Path $mdlKey -Force | Out-Null
        Set-ItemProperty $mdlKey 'DriverDate' ' 11 2017'
        Set-ItemProperty $mdlKey 'DriverVersion' '1.0.0.9'
        Set-ItemProperty $mdlKey 'ProductName' 'CanoScan LiDE 300'
        Set-ItemProperty $mdlKey 'InstallDirectory' "$env:windir\TWAIN_32\SG20\LiDE 300\"
        Set-ItemProperty $mdlKey 'CaddisLLDPath' 'CNQ1913D.TBL'
        Set-ItemProperty $mdlKey 'CaddisUIPath' 'CNUI011.TBL'
        New-ItemProperty $mdlKey 'ButtonNum' -PropertyType DWord -Value 4 -Force | Out-Null
        New-ItemProperty $mdlKey 'AvailableDriver' -PropertyType DWord -Value 1 -Force | Out-Null

        if (-not (Test-ScanGear)) { throw 'ScanGear files were copied but the data source is missing' }
        Write-Log 'ScanGear TWAIN installed (1200/2400 dpi available).' OK
        return $true
    }
    catch {
        Write-Log "ScanGear install failed: $($_.Exception.Message)" ERROR
        return $false
    }
}

function Uninstall-ScanGear {
    $keyExists = Test-Path 'HKLM:\SOFTWARE\WOW6432Node\Canon\ScanGear'
    $dirExists = Test-Path (Join-Path $env:windir 'twain_32\SG20')
    if (-not ($keyExists -or $dirExists)) { Write-Log 'ScanGear is not installed.'; return }

    if ($dirExists) {
        Remove-Item (Join-Path $env:windir 'twain_32\SG20') -Recurse -Force
        Write-Log 'Removed C:\Windows\twain_32\SG20'
    }
    if ($keyExists) {
        Remove-Item 'HKLM:\SOFTWARE\WOW6432Node\Canon\ScanGear' -Recurse -Force
        Write-Log 'Removed ScanGear registry keys'
    }
    Write-Log 'ScanGear removed. SysWOW64 files were left alone (shared with the WIA driver).' OK
}

function Restore-StiBackup {
    $dir = Join-Path $PSScriptRoot 'registry-backup'
    $reg = Get-ChildItem $dir -Filter 'STIProxyEvent-*.reg' -ErrorAction SilentlyContinue |
        Sort-Object LastWriteTime -Descending | Select-Object -First 1
    if (-not $reg) { Write-Log 'No handler backup found.' WARN; return }
    reg import $reg.FullName 2>$null | Out-Null
    if ($LASTEXITCODE -eq 0) { Write-Log "Restored button handlers from $($reg.Name)" OK }
    else { Write-Log "Could not import $($reg.Name)" WARN }
}

# ---------------------------------------------------------------- install ----
function Invoke-Install {
    Write-Section 'Install'

    if (-not (Test-Admin)) { throw 'Administrator rights are required.' }

    $scanner = Get-ScannerName
    if ($scanner) {
        Write-Log "Scanner detected: $scanner" OK
        if (-not $DeviceName) { $DeviceName = $scanner }
    }
    else {
        Write-Log 'No scanner detected. Plug the LiDE 300 in and let Windows install it' WARN
        Write-Log '(or run Windows Update > Optional updates), then install again.' WARN
        if (-not $DeviceName) { $DeviceName = 'CanoScan LiDE 300' }
    }

    if (-not (Test-Path $Naps2Path)) {
        $alt = 'C:\Program Files (x86)\NAPS2\NAPS2.Console.exe'
        if (Test-Path $alt) { $Naps2Path = $alt }
    }
    if (-not (Test-Path $Naps2Path)) {
        Write-Log "NAPS2 console not found at $Naps2Path" ERROR
        Write-Log 'Install the NAPS2 MSI first (not the Store build):' ERROR
        Write-Log '  https://github.com/cyanfish/naps2/releases  ->  naps2-<version>-win-x64.msi' ERROR
        if (-not $AllowMissingNaps2) { throw 'NAPS2 is required by the current scan engine. Aborting.' }
        Write-Log 'Continuing anyway (-AllowMissingNaps2). Scanning will fail until NAPS2 is installed.' WARN
    }
    else {
        Write-Log "NAPS2: $Naps2Path" OK
    }

    Build-Tool
    Write-SettingsFile
    Register-ButtonHandler
    if (-not $NoShortcuts) { New-Shortcuts }

    # ScanGear (high resolution) ---------------------------------------------
    if (Test-ScanGear) {
        Write-Log 'ScanGear present: 1200/2400 dpi available.' OK
    }
    elseif ($SkipScanGear) {
        Write-Log 'Skipping ScanGear: scans capped at 600 dpi.' WARN
    }
    else {
        $wanted = $WithScanGear
        if (-not $wanted -and -not $Quiet) {
            Write-Log 'ScanGear (needed above 600 dpi) is not installed.'
            $wanted = Read-YesNo '  Install 1200/2400 dpi support now?' $true
        }

        if ($wanted) {
            $pkg = $ScanGearPackage
            if (-not $pkg) { $pkg = Find-PackageNear }

            if (-not $pkg -and -not $Quiet) {
                Write-Host '  No Canon package found next to setup.bat.'
                $choice = Read-Host '  [d] download from Canon   [f] use a local file   [s] skip  (default d)'
                if ([string]::IsNullOrWhiteSpace($choice)) { $choice = 'd' }
                switch ($choice.Trim().ToLowerInvariant()) {
                    'f' { $pkg = Read-Host '  Path to sc68-win-lide300-*.exe' }
                    's' { Write-Log 'Skipped ScanGear.' WARN }
                    default { $pkg = Get-CanonPackage }
                }
            }
            elseif (-not $pkg) {
                $pkg = Get-CanonPackage
            }

            if ($pkg) { Install-ScanGear -Package $pkg | Out-Null }
        }
        else {
            Write-Log 'ScanGear not installed: scans capped at 600 dpi.' WARN
        }
    }

    # Verification ------------------------------------------------------------
    Write-Section 'Verification'
    $exe = Join-Path $ToolDir 'CanonScan.exe'
    if (Test-Path $exe) { Write-Log "Program:    $exe" OK } else { Write-Log "Program missing: $exe" ERROR }
    if (Test-ButtonHandler) { Write-Log 'Buttons:    registered' OK } else { Write-Log 'Buttons:    NOT registered' ERROR }
    if (Test-Path (Join-Path $ToolDir 'settings.ini')) { Write-Log 'Settings:   ok' OK } else { Write-Log 'Settings:   missing' WARN }
    $sg = if (Test-ScanGear) { 'installed (max 2400 dpi)' } else { 'not installed (max 600 dpi)' }
    Write-Log "ScanGear:   $sg"

    $out = ((Select-String -Path (Join-Path $ToolDir 'settings.ini') -Pattern '^output=' -ErrorAction SilentlyContinue |
            Select-Object -First 1).Line -replace '^output=', '').Trim()
    if ($out) { Write-Log "Scans go to: $out" OK }

    Write-Section 'Done'
    Write-Log 'PDF / AUTO SCAN scan, COPY / SEND open settings.' OK
    $script:Changed = $true
}

# -------------------------------------------------------------- uninstall ----
function Invoke-Uninstall {
    Write-Section 'Uninstall'

    if (-not (Test-Admin)) { throw 'Administrator rights are required.' }

    $removeSG = [bool]$RemoveScanGear
    $removeDir = [bool]$RemoveToolDir

    if (-not $Quiet) {
        if (-not $script:GivenRemoveSG) {
            $removeSG = Read-YesNo 'Remove ScanGear (removes 1200/2400 dpi support)?' $false
        }
        if (-not $script:GivenRemoveDir) {
            $removeDir = Read-YesNo "Delete the program folder $ToolDir too?" $false
        }
        if (-not $script:GivenRestore) {
            if (Read-YesNo 'Restore the previous button handlers from backup?' $false) { $RestoreStiBackup = $true }
        }
    }

    Get-Process CanonScan -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue

    Unregister-ButtonHandler
    Remove-Shortcuts

    if ($RestoreStiBackup) { Restore-StiBackup }
    if ($removeSG) { Uninstall-ScanGear }

    if ($removeDir) {
        if (Test-Path $ToolDir) {
            Remove-Item $ToolDir -Recurse -Force
            Write-Log "Deleted $ToolDir" OK
        }
    }
    elseif (Test-Path $ToolDir) {
        Write-Log "Kept $ToolDir (settings and log preserved)." INFO
    }

    Write-Section 'Done'
    Write-Log 'Uninstall complete.' OK
    $script:Changed = $true
}

# ------------------------------------------------------------------- menu ----
function Show-Status {
    $scanner = Get-ScannerName
    $exe = Join-Path $ToolDir 'CanonScan.exe'
    Write-Host ''
    Write-Host '  CanoScan LiDE 300 - one-press scanning' -ForegroundColor White
    Write-Host '  --------------------------------------' -ForegroundColor DarkGray
    Write-Host ('  scanner  : {0}' -f $(if ($scanner) { $scanner } else { 'not detected' })) -ForegroundColor $(if ($scanner) { 'Green' } else { 'Yellow' })
    Write-Host ('  program  : {0}' -f $(if (Test-Path $exe) { $exe } else { 'not installed' }))
    Write-Host ('  buttons  : {0}' -f $(if (Test-ButtonHandler) { 'registered' } else { 'not registered' }))
    Write-Host ('  ScanGear : {0}' -f $(if (Test-ScanGear) { 'installed (up to 2400 dpi)' } else { 'not installed (max 600 dpi)' }))
    Write-Host ('  NAPS2    : {0}' -f $(if (Test-Path $Naps2Path) { 'found' } else { 'MISSING' })) -ForegroundColor $(if (Test-Path $Naps2Path) { 'Gray' } else { 'Yellow' })
    $ini = Join-Path $ToolDir 'settings.ini'
    if (Test-Path $ini) {
        $line = (Select-String -Path $ini -Pattern '^output=' | Select-Object -First 1).Line
        if ($line) { Write-Host ('  saves to : {0}' -f ($line -replace '^output=', '')) }
    }
    Write-Host ''
}

function Invoke-CustomInstall {
    Write-Host ''
    $t = Read-Host "  Program folder [$ToolDir]"
    if (-not [string]::IsNullOrWhiteSpace($t)) { $ToolDir = $t.Trim() }

    $defaultScans = if ($ScanDir) { $ScanDir } else { Join-Path ([Environment]::GetFolderPath('MyPictures')) 'Scans' }
    $s = Read-Host "  Save scans to [$defaultScans]"
    if (-not [string]::IsNullOrWhiteSpace($s)) { $ScanDir = $s.Trim() } else { $ScanDir = $defaultScans }

    $d = Read-Host "  Resolution in dpi [$Dpi]"
    if (-not [string]::IsNullOrWhiteSpace($d)) {
        $parsed = 0
        if ([int]::TryParse($d.Trim(), [ref]$parsed)) { $Dpi = $parsed }
    }

    $Force = $false
    if (Test-Path (Join-Path $ToolDir 'settings.ini')) {
        $Force = Read-YesNo '  Existing settings found - overwrite them?' $false
    }

    Invoke-Install
}

function Show-Menu {
    while ($true) {
        Show-Status
        Write-Host '  1) Install or repair (defaults)' -ForegroundColor White
        Write-Host '  2) Install with custom paths / settings'
        Write-Host '  3) Uninstall'
        Write-Host '  4) Exit'
        Write-Host ''
        $choice = Read-Host '  Choose [1]'
        if ([string]::IsNullOrWhiteSpace($choice)) { $choice = '1' }
        switch ($choice.Trim()) {
            '1' { Invoke-Install; return }
            '2' { Invoke-CustomInstall; return }
            '3' { Invoke-Uninstall; return }
            '4' { Write-Log 'Exited from menu.'; return }
            default { Write-Host '  Please choose 1-4.' -ForegroundColor Yellow }
        }
    }
}

# ------------------------------------------------------------------- main ----
Write-Log ('=' * 66)
Write-Log 'CanoScan LiDE 300 setup started'
Write-Log ('=' * 66)

try {
    if (-not (Test-Admin)) {
        Write-Log 'This needs Administrator rights. Right-click setup.bat > Run as administrator.' ERROR
        exit 1
    }

    if ($Install -and $Uninstall) { throw 'Choose either -Install or -Uninstall, not both.' }

    if ($Install) { Invoke-Install }
    elseif ($Uninstall) { Invoke-Uninstall }
    else { Show-Menu }

    if ($script:Changed) { Write-Log "Log written to $script:LogFile" }
    exit 0
}
catch {
    Write-Log "FAILED: $($_.Exception.Message)" ERROR
    exit 1
}
