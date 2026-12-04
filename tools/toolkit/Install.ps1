<#
.SYNOPSIS
    Installs the Oyster Toolkit tray app: one tray icon with quick switches and settings for every tool.

.DESCRIPTION
    1. Builds OysterToolkit.exe from OysterToolkit.cs and the .xaml layouts with the
       C# compiler that ships with Windows, into %LOCALAPPDATA%\OysterToolkit\App.
    2. Starts it at sign-in (a value in HKCU\...\Run, no admin rights) and adds it to the Start menu.
    3. Starts it and opens the settings window.

    Safe to re-run: it replaces the app and keeps your settings.
    When the setup app or an automatic update runs it (WUT_QUIET=1), it starts the app in the
    tray without opening the settings window, and leaves "Start with Windows" as you set it.

.PARAMETER NoStart
    Install but don't start it now.
#>
[CmdletBinding()]
param(
    [switch]$NoStart
)

$ErrorActionPreference = 'Stop'

# Started from inside an MSIX-packaged app (Claude desktop, some terminals), AppData is redirected
# into that app's package folder and Windows never sees the install. Run this script again outside
# the package (Win32_Process.Create starts it unpackaged) and wait for it.
if ($env:WUT_UNPACKAGED -ne '1' -and $MyInvocation.MyCommand.Path) {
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
            $sets = "`$env:WUT_UNPACKAGED='1'; "
            foreach ($n in 'WUT_MODE', 'WUT_TOOLS', 'WUT_QUIET') {
                $v = [Environment]::GetEnvironmentVariable($n)
                if ($v) { $sets += "`$env:$n='" + $v.Replace("'", "''") + "'; " }
            }
            $inner = $sets + "& '" + $MyInvocation.MyCommand.Path.Replace("'", "''") + "'" + $(if ($NoStart) { ' -NoStart' } else { '' })
            $cmdLine = '"' + $winPS + '" -NoProfile -ExecutionPolicy Bypass -Command "' + $inner.Replace('"', '\"') + '"'
            $r = Invoke-CimMethod -ClassName Win32_Process -MethodName Create -Arguments @{ CommandLine = $cmdLine; CurrentDirectory = (Split-Path -Parent $MyInvocation.MyCommand.Path) }
            if ($r.ReturnValue -eq 0) { Wait-Process -Id $r.ProcessId -ErrorAction SilentlyContinue; return }
        } catch { }
    }
}

$here    = Split-Path -Parent $MyInvocation.MyCommand.Path
$dataDir = Join-Path $env:LOCALAPPDATA 'OysterToolkit'
$appDir  = Join-Path $dataDir 'App'
$srcDir  = Join-Path $appDir 'src'
$exe     = Join-Path $appDir 'OysterToolkit.exe'
$runKey  = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run'
$fw      = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
if (-not (Test-Path -LiteralPath (Join-Path $fw 'csc.exe'))) { $fw = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319' }
$csc     = Join-Path $fw 'csc.exe'
$wpf     = Join-Path $fw 'WPF'
$sources = 'OysterToolkit.cs', 'Theme.xaml', 'MainWindow.xaml', 'Flyout.xaml'
$quiet   = $env:WUT_QUIET -eq '1'
# Before the rename (tray app 1.29) the toolkit was Windows Unlocked Toolkit, in its own folder.
$oldName = 'WindowsUnlockedToolkit'
$oldExe  = Join-Path $env:LOCALAPPDATA "$oldName\App\$oldName.exe"
$hadApp  = (Test-Path -LiteralPath $exe) -or (Test-Path -LiteralPath $oldExe)

function Write-Step([string]$text) { Write-Host "==> $text" -ForegroundColor Cyan }
function Write-Info([string]$text) { Write-Host "    $text" }

try {
    Write-Host ''
    Write-Host 'Oyster Toolkit tray app - install' -ForegroundColor Cyan
    Write-Host ''

    foreach ($f in $sources) {
        if (-not (Test-Path -LiteralPath (Join-Path $here $f))) { throw "Missing $f. Keep it in the same folder as Install.ps1." }
    }
    if (-not (Test-Path -LiteralPath $csc)) { throw "The C# compiler wasn't found at $csc (it's part of .NET Framework 4.x, built into Windows 10 and 11)." }
    if (-not (Test-Path -LiteralPath (Join-Path $wpf 'PresentationFramework.dll'))) { throw "Windows Presentation Foundation wasn't found in $wpf (it's part of .NET Framework 4.x)." }

    Write-Step 'Closing the running copy'
    if (Get-Process -Name 'OysterToolkit' -ErrorAction SilentlyContinue) {
        if (Test-Path -LiteralPath $exe) { Start-Process -FilePath $exe -ArgumentList '--exit' -Wait -WindowStyle Hidden }
        Get-Process -Name 'OysterToolkit' -ErrorAction SilentlyContinue | Stop-Process -Force
        Start-Sleep -Milliseconds 500
        Write-Info 'closed'
    } else {
        Write-Info 'not running'
    }
    if (Get-Process -Name $oldName -ErrorAction SilentlyContinue) {
        if (Test-Path -LiteralPath $oldExe) { Start-Process -FilePath $oldExe -ArgumentList '--exit' -Wait -WindowStyle Hidden }
        Get-Process -Name $oldName -ErrorAction SilentlyContinue | Stop-Process -Force
        Start-Sleep -Milliseconds 500
        Write-Info 'closed the Windows Unlocked Toolkit app (the old name)'
    }

    Write-Step 'Building the tray app'
    New-Item -ItemType Directory -Force -Path $srcDir | Out-Null
    foreach ($f in $sources) { Copy-Item -LiteralPath (Join-Path $here $f) -Destination (Join-Path $srcDir $f) -Force }
    $cscArgs = @('/nologo', '/target:winexe', '/optimize+', "/lib:$wpf",
                 '/r:PresentationFramework.dll', '/r:PresentationCore.dll', '/r:WindowsBase.dll', '/r:System.Xaml.dll',
                 '/r:System.Xml.dll', '/r:System.Windows.Forms.dll', '/r:System.Drawing.dll')
    foreach ($x in 'Theme.xaml', 'MainWindow.xaml', 'Flyout.xaml') { $cscArgs += "/resource:$(Join-Path $srcDir $x),$x" }
    # Built twice: first to draw the app icon (--make-icon), then with that icon inside, so the
    # taskbar, Start menu and Alt+Tab show the toolkit's oyster instead of a blank program icon.
    $plain = Join-Path $srcDir 'OysterToolkit-noicon.exe'
    $ico = Join-Path $srcDir 'toolkit.ico'
    $buildOutput = & $csc @cscArgs "/out:$plain" (Join-Path $srcDir 'OysterToolkit.cs') 2>&1
    if ($LASTEXITCODE -ne 0) {
        $buildOutput | Where-Object { $_ -match 'error' } | ForEach-Object { Write-Host "    $_" -ForegroundColor Red }
        throw 'Building OysterToolkit.exe failed (see errors above).'
    }
    $iconArg = @()
    $p = Start-Process -FilePath $plain -ArgumentList '--make-icon', "`"$ico`"" -Wait -PassThru -WindowStyle Hidden
    if ($p.ExitCode -eq 0 -and (Test-Path -LiteralPath $ico)) { $iconArg = @("/win32icon:$ico") }
    else { Write-Info 'could not draw the app icon; using the plain one' }
    $buildOutput = & $csc @cscArgs @iconArg "/out:$exe" (Join-Path $srcDir 'OysterToolkit.cs') 2>&1
    if ($LASTEXITCODE -ne 0) {
        $buildOutput | Where-Object { $_ -match 'error' } | ForEach-Object { Write-Host "    $_" -ForegroundColor Red }
        throw 'Building OysterToolkit.exe failed (see errors above).'
    }
    Remove-Item -LiteralPath $plain -Force -ErrorAction SilentlyContinue
    Write-Info "built $exe"

    Write-Step 'Start at sign-in'
    if (-not (Test-Path $runKey)) { New-Item -Path $runKey -Force | Out-Null }
    $hadRun = ($null -ne (Get-ItemProperty -Path $runKey -Name 'OysterToolkit' -ErrorAction SilentlyContinue)) -or
              ($null -ne (Get-ItemProperty -Path $runKey -Name $oldName -ErrorAction SilentlyContinue))
    Remove-ItemProperty -Path $runKey -Name $oldName -ErrorAction SilentlyContinue
    if ($quiet -and $hadApp -and -not $hadRun) {
        Write-Info 'left off, as you set it in the app'
    } else {
        Set-ItemProperty -Path $runKey -Name 'OysterToolkit' -Value ('"' + $exe + '"')
        Write-Info 'added (turn it off any time in the app: Updates and about > Start with Windows)'
    }
    Remove-Item -LiteralPath (Join-Path ([Environment]::GetFolderPath('Programs')) 'Windows Unlocked Toolkit.lnk') -Force -ErrorAction SilentlyContinue
    Remove-Item -LiteralPath (Split-Path -Parent $oldExe) -Recurse -Force -ErrorAction SilentlyContinue
    $menuLink = Join-Path ([Environment]::GetFolderPath('Programs')) 'Oyster Toolkit.lnk'
    $lnk = (New-Object -ComObject WScript.Shell).CreateShortcut($menuLink)
    $lnk.TargetPath = $exe
    $lnk.Arguments = '--settings'
    $lnk.WorkingDirectory = $appDir
    $lnk.Description = 'Settings for Oyster Toolkit'
    $lnk.Save()
    Write-Info 'added to the Start menu'
    # Windows keeps a cache of program icons, so a pinned taskbar button or the Start menu could go on showing the
    # old oyster after an update. Ask it to refresh its icons (no window opens).
    try { Start-Process -FilePath (Join-Path $env:SystemRoot 'System32\ie4uinit.exe') -ArgumentList '-show' -WindowStyle Hidden -ErrorAction Stop } catch { }

    if ($NoStart) {
        Write-Step 'Not starting it now (-NoStart); it starts at your next sign-in.'
    } else {
        Write-Step 'Starting'
        if ($quiet) { Start-Process -FilePath $exe -WorkingDirectory $appDir }
        else { Start-Process -FilePath $exe -ArgumentList '--settings' -WorkingDirectory $appDir }
        Write-Info 'The toolkit is in the system tray (click the ^ arrow next to the clock if you do not see it).'
    }

    Write-Host ''
    Write-Host 'The toolkit tray app is installed.' -ForegroundColor Green
    Write-Host '  Click its tray icon for quick switches, or "Open settings" for everything else.'
    Write-Host '  Tip: drag the icon from the ^ overflow onto the taskbar to keep it in view.'
}
catch {
    Write-Host ''
    Write-Host 'Install failed:' -ForegroundColor Red
    Write-Host $_.Exception.Message -ForegroundColor Red
    exit 1
}
