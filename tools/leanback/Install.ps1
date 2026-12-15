<#
.SYNOPSIS
    Installs Leanback Mode for Windows: Leanback mode when a controller turns on, plus controller-as-mouse.

.DESCRIPTION
    1. Installs AntiMicroX (free, open-source controller-to-mouse app) with winget if it isn't
       installed yet. Windows may ask for admin approval for that one step.
    2. Adds the Leanback controller layout to AntiMicroX. Your other AntiMicroX settings and
       layouts are left alone.
    3. Builds LeanbackMode.exe from LeanbackMode.cs with the C# compiler that ships with Windows,
       into %LOCALAPPDATA%\LeanbackMode.
    4. Upgrades an older "Controller TV Mode" install, keeping its settings.
    5. Adds both apps to your Startup folder so they run (tray only) at sign-in, adds Leanback Mode
       to the Start menu, and starts them.

    Safe to re-run: it updates everything in place and keeps your settings.

.PARAMETER NoStart
    Install everything but don't start the apps now.
#>
[CmdletBinding()]
param(
    [switch]$NoStart
)

$ErrorActionPreference = 'Stop'

# Started from inside an MSIX-packaged app (Claude desktop, some terminals), AppData is redirected
# into that app's package folder and Windows never sees the install. Run this script again outside
# the package (Win32_Process.Create starts it unpackaged) and wait for it. Same guard as the tray app's.
if ($env:OYSTER_UNPACKAGED -ne '1' -and $MyInvocation.MyCommand.Path) {
    $packaged = $false
    try {
        if (-not ('OysterPkg' -as [type])) {
            Add-Type -TypeDefinition 'using System; using System.Text; using System.Runtime.InteropServices; public static class OysterPkg { [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern int GetCurrentPackageFullName(ref int len, StringBuilder name); public static int Check() { int n = 0; return GetCurrentPackageFullName(ref n, null); } }'
        }
        $packaged = ([OysterPkg]::Check() -ne 15700)
    } catch { }
    if ($packaged) {
        try {
            $winPS = Join-Path $env:SystemRoot 'System32\WindowsPowerShell\v1.0\powershell.exe'
            $sets = "`$env:OYSTER_UNPACKAGED='1'; "
            foreach ($n in 'OYSTER_MODE', 'OYSTER_TOOLS', 'OYSTER_QUIET') {
                $v = [Environment]::GetEnvironmentVariable($n)
                if ($v) { $sets += "`$env:$n='" + $v.Replace("'", "''") + "'; " }
            }
            $inner = $sets + "& '" + $MyInvocation.MyCommand.Path.Replace("'", "''") + "'" + $(if ($NoStart) { ' -NoStart' } else { '' })
            $cmdLine = '"' + $winPS + '" -NoProfile -ExecutionPolicy Bypass -Command "' + $inner.Replace('"', '\"') + '"'
            $r = Invoke-CimMethod -ClassName Win32_Process -MethodName Create -Arguments @{ CommandLine = $cmdLine; CurrentDirectory = (Split-Path -Parent $MyInvocation.MyCommand.Path) }
            if ($r.ReturnValue -eq 0) {
                $code = 0
                try { $p = Get-Process -Id $r.ProcessId -ErrorAction Stop; $null = $p.Handle; $p.WaitForExit(); $code = $p.ExitCode }
                catch { Wait-Process -Id $r.ProcessId -ErrorAction SilentlyContinue }
                exit $code
            }
        } catch { }
    }
}

$here       = $PSScriptRoot
$local      = $env:LOCALAPPDATA
$amxExe     = Join-Path $env:ProgramFiles 'AntiMicroX\bin\antimicrox.exe'
$amxDir     = Join-Path $local 'antimicrox'
$amxProfile = Join-Path $amxDir 'profiles\controller-mouse.amgp'
$appDir     = Join-Path $local 'LeanbackMode'
$appExe     = Join-Path $appDir 'LeanbackMode.exe'
$oldDir     = Join-Path $local 'ControllerTVMode'   # name used before Leanback Mode
$startup    = [Environment]::GetFolderPath('Startup')
$csc        = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path -LiteralPath $csc)) { $csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\csc.exe' }

function Write-Step([string]$text) { Write-Host "==> $text" -ForegroundColor Cyan }
function Write-Info([string]$text) { Write-Host "    $text" }

function New-Shortcut([string]$path, [string]$target, [string]$arguments, [string]$description) {
    $shell = New-Object -ComObject WScript.Shell
    $lnk = $shell.CreateShortcut($path)
    $lnk.TargetPath = $target
    $lnk.Arguments = $arguments
    $lnk.WorkingDirectory = Split-Path $target -Parent
    $lnk.Description = $description
    $lnk.WindowStyle = 7 # minimized (both apps are tray-only anyway)
    $lnk.Save()
    Write-Info "starts at sign-in: $(Split-Path $path -Leaf)"
}

try {
    Write-Host ''
    Write-Host 'Leanback Mode for Windows - install' -ForegroundColor Cyan
    Write-Host ''

    # ------------------------------------------------------------ checks

    foreach ($f in 'LeanbackMode.cs', 'antimicrox_settings.ini', 'controller-mouse.amgp') {
        if (-not (Test-Path -LiteralPath (Join-Path $here $f))) { throw "Missing $f. Keep it in the same folder as Install.ps1." }
    }
    if (-not (Test-Path -LiteralPath $csc)) { throw "The C# compiler wasn't found at $csc (it's part of .NET Framework 4.x, built into Windows 10 and 11)." }

    # ------------------------------------------------------------ 1. AntiMicroX

    Write-Step 'AntiMicroX (turns the controller into a mouse)'
    if (Test-Path -LiteralPath $amxExe) {
        Write-Info 'already installed'
    } else {
        if (-not (Get-Command winget -ErrorAction SilentlyContinue)) {
            throw 'winget is not available. Install AntiMicroX from https://github.com/AntiMicroX/antimicrox/releases, then run this installer again.'
        }
        Write-Info 'installing with winget (approve the admin prompt if Windows shows one)...'
        winget install --id AntiMicroX.antimicrox -e --silent --accept-package-agreements --accept-source-agreements | Out-Host
        if (-not (Test-Path -LiteralPath $amxExe)) { throw "AntiMicroX didn't install to $amxExe." }
    }

    # ------------------------------------------------------------ 2. stop running copies

    Write-Step 'Stopping running copies'
    # Stopped directly (not "--exit") so your current Leanback/desktop mode stays as it is;
    # the new copy picks it up when it starts.
    foreach ($name in 'antimicrox', 'LeanbackMode', 'ControllerTVMode') {
        $procs = Get-Process -Name $name -ErrorAction SilentlyContinue
        if ($procs) { $procs | Stop-Process -Force; Write-Info "stopped $name" }
    }
    Start-Sleep -Milliseconds 800

    # ------------------------------------------------------------ 3. AntiMicroX layout

    Write-Step 'Controller layout'
    New-Item -ItemType Directory -Force -Path (Split-Path $amxProfile -Parent) | Out-Null
    $newProfile = [IO.File]::ReadAllText((Join-Path $here 'controller-mouse.amgp'))
    # A copy of the layout as it was last shipped, to tell your own changes (made in the toolkit
    # tray app) from an older default. Your changes are kept; an untouched layout gets the new default.
    $shipped = Join-Path $appDir 'controller-mouse.shipped.amgp'
    New-Item -ItemType Directory -Force -Path $appDir | Out-Null
    $current = if (Test-Path -LiteralPath $amxProfile) { [IO.File]::ReadAllText($amxProfile) } else { $null }
    $lastShipped = if (Test-Path -LiteralPath $shipped) { [IO.File]::ReadAllText($shipped) } else { $null }
    if ($null -ne $current -and $current -ne $newProfile -and $null -ne $lastShipped -and $current -ne $lastShipped) {
        [IO.File]::WriteAllText("$amxProfile.new", $newProfile)
        Write-Info 'kept your customized layout (the new default is saved next to it as controller-mouse.amgp.new)'
    } else {
        if ($null -ne $current -and $current -ne $newProfile) {
            Copy-Item -LiteralPath $amxProfile -Destination "$amxProfile.bak" -Force
            Write-Info 'backed up your previous layout as controller-mouse.amgp.bak'
        }
        [IO.File]::WriteAllText($amxProfile, $newProfile)
        Write-Info 'installed controller-mouse.amgp'
    }
    [IO.File]::WriteAllText($shipped, $newProfile)
    $amxSettings = Join-Path $amxDir 'antimicrox_settings.ini'
    if (Test-Path -LiteralPath $amxSettings) {
        Write-Info 'kept your existing AntiMicroX settings'
    } else {
        Copy-Item -LiteralPath (Join-Path $here 'antimicrox_settings.ini') -Destination $amxSettings
        Write-Info 'installed AntiMicroX settings (start in tray, smooth mouse)'
    }

    # ------------------------------------------------------------ 4. Leanback Mode app

    Write-Step 'Building Leanback Mode'
    New-Item -ItemType Directory -Force -Path (Join-Path $appDir 'src') | Out-Null
    $srcCopy = Join-Path $appDir 'src\LeanbackMode.cs'
    Copy-Item -LiteralPath (Join-Path $here 'LeanbackMode.cs') -Destination $srcCopy -Force
    $cscArgs = @('/nologo', '/target:winexe', '/optimize+', '/r:System.Windows.Forms.dll', '/r:System.Drawing.dll')
    # Built twice: first plain, to draw the controller icon (--make-icon), then with that icon inside, so the
    # Start menu, Windows search and Task Manager show the controller instead of a blank program icon.
    $plainExe = Join-Path $appDir 'src\LeanbackMode-noicon.exe'
    $ico = Join-Path $appDir 'src\leanback.ico'
    $buildOutput = & $csc @cscArgs "/out:$plainExe" $srcCopy 2>&1
    if ($LASTEXITCODE -ne 0) {
        $buildOutput | Where-Object { $_ -match 'error' } | ForEach-Object { Write-Host "    $_" -ForegroundColor Red }
        throw 'Building LeanbackMode.exe failed (see errors above).'
    }
    $iconArg = @()
    Remove-Item -LiteralPath $ico -Force -ErrorAction SilentlyContinue
    $p = Start-Process -FilePath $plainExe -ArgumentList '--make-icon', "`"$ico`"" -Wait -PassThru -WindowStyle Hidden
    if ($p.ExitCode -eq 0 -and (Test-Path -LiteralPath $ico)) { $iconArg = @("/win32icon:$ico") }
    else { Write-Info 'could not draw the app icon; using the plain one' }
    $buildOutput = & $csc @cscArgs @iconArg "/out:$appExe" $srcCopy 2>&1
    if ($LASTEXITCODE -ne 0) {
        $buildOutput | Where-Object { $_ -match 'error' } | ForEach-Object { Write-Host "    $_" -ForegroundColor Red }
        throw 'Building LeanbackMode.exe failed (see errors above).'
    }
    Remove-Item -LiteralPath $plainExe -Force -ErrorAction SilentlyContinue
    Write-Info "built $appExe"

    # Upgrade from Controller TV Mode: keep its settings and current mode, then remove it.
    if (Test-Path -LiteralPath $oldDir) {
        foreach ($f in 'settings.ini', 'state.ini') {
            $from = Join-Path $oldDir $f
            $to = Join-Path $appDir $f
            if ((Test-Path -LiteralPath $from) -and -not (Test-Path -LiteralPath $to)) {
                Copy-Item -LiteralPath $from -Destination $to
                Write-Info "kept your Controller TV Mode $f"
            }
        }
        Remove-Item -LiteralPath $oldDir -Recurse -Force -ErrorAction SilentlyContinue
        Write-Info 'removed the old Controller TV Mode app (Leanback Mode replaces it)'
    }
    if (-not (Test-Path -LiteralPath (Join-Path $appDir 'settings.ini'))) {
        Write-Info 'settings will be created on first start, using your current display scaling as "desktop mode"'
    }

    # ------------------------------------------------------------ 5. startup + start

    Write-Step 'Start at sign-in'
    $oldShortcut = Join-Path $startup 'Controller TV Mode.lnk'
    if (Test-Path -LiteralPath $oldShortcut) { Remove-Item -LiteralPath $oldShortcut -Force }
    # Something you turned off in the toolkit tray app keeps its shortcut in its "turned-off"
    # folder. It's refreshed there, so it stays off (updates included).
    $parked = Join-Path $local 'OysterToolkit\turned-off'
    $amxLnk = 'AntiMicroX (controller mouse).lnk'
    $leanLnk = 'Leanback Mode.lnk'
    $amxOff = Test-Path -LiteralPath (Join-Path $parked $amxLnk)
    $leanOff = Test-Path -LiteralPath (Join-Path $parked $leanLnk)
    $amxDest = if ($amxOff) { $parked } else { $startup }
    $leanDest = if ($leanOff) { $parked } else { $startup }
    New-Shortcut (Join-Path $amxDest $amxLnk) $amxExe "--tray --profile `"$amxProfile`"" 'Controller as mouse (AntiMicroX, tray only)'
    New-Shortcut (Join-Path $leanDest $leanLnk) $appExe '' 'Leanback mode while a game controller is on'
    # Start menu entry, so you can find it in Windows search. Opening it also brings the controller mouse back if it was quit.
    $programs = [Environment]::GetFolderPath('Programs')
    New-Shortcut (Join-Path $programs $leanLnk) $appExe '--open' 'Leanback Mode: couch-friendly mode for a game controller'
    # Windows keeps the old blank icon in its icon cache until told to look again.
    $ie4 = Join-Path $env:WINDIR 'System32\ie4uinit.exe'
    if (Test-Path -LiteralPath $ie4) { try { Start-Process -FilePath $ie4 -ArgumentList '-show' -WindowStyle Hidden -Wait } catch { } }
    if ($amxOff) { Write-Info 'the controller mouse is turned off in the toolkit, so it stays off' }
    if ($leanOff) { Write-Info 'Leanback Mode is turned off in the toolkit, so it stays off' }

    if ($NoStart) {
        Write-Step 'Not starting the apps (-NoStart); they start at your next sign-in.'
    } else {
        Write-Step 'Starting'
        if (-not $amxOff) { Start-Process -FilePath $amxExe -ArgumentList '--tray', '--profile', "`"$amxProfile`"" -WorkingDirectory (Split-Path $amxExe -Parent) }
        if (-not $leanOff) { Start-Process -FilePath $appExe -WorkingDirectory $appDir }
        Write-Info 'AntiMicroX and Leanback Mode are running in the system tray.'
    }

    Write-Host ''
    Write-Host 'Leanback Mode is installed.' -ForegroundColor Green
    Write-Host '  Turn a controller on for Leanback mode (bigger text and pointer); turn it off for desktop mode.'
    Write-Host '  Ctrl+Alt+T switches modes any time. Settings: right-click the TV icon in the tray > Edit settings.'
}
catch {
    Write-Host ''
    Write-Host 'Install failed:' -ForegroundColor Red
    Write-Host $_.Exception.Message -ForegroundColor Red
    exit 1
}
