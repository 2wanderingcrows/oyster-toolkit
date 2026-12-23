# Startup Minimizer - installer
#
# Builds StartupMinimizer.exe from StartupMinimizer.cs using the C# compiler that is built into
# Windows, puts it in %LOCALAPPDATA%\StartupMinimizer and sets it to run when you sign in.
# Nothing is downloaded and no admin rights are needed.
# Safe to run again: your settings.ini is kept.

$ErrorActionPreference = 'Stop'
$AppName  = 'StartupMinimizer'
$here     = Split-Path -Parent $MyInvocation.MyCommand.Path
$source   = Join-Path $here 'StartupMinimizer.cs'
$target   = Join-Path $env:LOCALAPPDATA $AppName
$exe      = Join-Path $target "$AppName.exe"
$settings = Join-Path $target 'settings.ini'
$log      = Join-Path $target 'log.txt'
$runKey   = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run'
if (-not (Test-Path -LiteralPath $runKey)) { New-Item -Path $runKey -Force | Out-Null }   # missing on a brand-new Windows account
$runValue = '"' + $exe + '" --signin'

function Say([string]$Text, [string]$Color = 'Gray') { Write-Host $Text -ForegroundColor $Color }

try {
    Say ''
    Say 'Startup Minimizer - install' 'Cyan'
    Say ''

    if (-not (Test-Path -LiteralPath $source)) {
        throw "StartupMinimizer.cs wasn't found next to this installer. Extract the whole zip to a folder first, then run Install.cmd from that folder."
    }

    Say '1/4  Stopping any copy that is already running...'
    Get-Process -Name $AppName -ErrorAction SilentlyContinue | Stop-Process -Force
    Start-Sleep -Milliseconds 300
    New-Item -ItemType Directory -Force -Path $target | Out-Null

    # The first version was a PowerShell script started from a shortcut in the Startup folder.
    # Retire it; its settings.ini uses the same App= lines, so it is kept as it is.
    $oldLnk = Join-Path ([Environment]::GetFolderPath('Startup')) 'Minimize Startup Apps.lnk'
    if (Test-Path -LiteralPath $oldLnk) { Remove-Item -LiteralPath $oldLnk -Force; Say '     Retired the older script version (your apps list is kept).' }
    Remove-Item -LiteralPath (Join-Path $target 'minimize-startup-apps.ps1') -Force -ErrorAction SilentlyContinue

    if (-not (Test-Path -LiteralPath $settings)) {
        $lines = @(
            '# Startup Minimizer settings. The toolkit tray app edits this file; you can too.',
            '# Changes apply at your next sign-in.',
            '#',
            '# Apps to minimize when they open, one per line:  App=<process name>|<window title pattern>',
            '# The process name is without .exe (see Task Manager > Details). The title pattern is optional',
            '# (a regular expression), handy for web apps: App=msedge|^Google Keep',
            '#',
            '# Startup apps to open a little later:  Later=run|<name in the Run list>  or  Later=startup|<file.lnk>',
            'LaterSeconds=60',
            '#',
            '# How long after sign-in to keep watching for the apps above (minutes).',
            'WatchMinutes=3',
            '#',
            '# Wait this long after a window appears before minimizing it (milliseconds).',
            'MinimizeDelayMs=800',
            'Log=true'
        )
        [System.IO.File]::WriteAllLines($settings, $lines)
        Say '     Created settings.ini. Pick your apps in the toolkit tray app.'
    } else {
        Say '     Keeping your settings.ini.'
    }

    $prebuilt = Join-Path $here "$AppName.exe"
    if (Test-Path -LiteralPath $prebuilt) {
        Say '2/4  Copying the app (built from this source on GitHub)...'
        if (Test-Path -LiteralPath $exe) { Remove-Item -LiteralPath $exe -Force }
        Copy-Item -LiteralPath $prebuilt -Destination $exe -Force
    } else {
        Say '2/4  Building it with the compiler built into Windows...'
        & (Join-Path $here 'Build.ps1') -Out $exe
    }

    Say '3/4  Setting it to run when you sign in...'
    # If you turned Startup Minimizer off in the toolkit, leave it off.
    $parked = Join-Path $env:LOCALAPPDATA 'OysterToolkit\turned-off\StartupMinimizer.run.txt'
    if (Test-Path -LiteralPath $parked) {
        [System.IO.File]::WriteAllText($parked, $runValue)
        Say '     It is turned off in the toolkit, so it stays off. Turn it on from the toolkit when you want it.'
    } else {
        Set-ItemProperty -Path $runKey -Name $AppName -Value $runValue
        Say '4/4  Holding back the apps you set to open later...'
        $p = Start-Process -FilePath $exe -ArgumentList '--apply' -PassThru -WindowStyle Hidden
        $p.WaitForExit(15000) | Out-Null
    }

    Say ''
    Say 'Done! Startup Minimizer is installed.' 'Green'
    Say ''
    Say 'Pick which apps open minimized or a little later in the toolkit tray app (Startup Minimizer page),'
    Say "or edit $settings"
    Say 'It does its work the next time you sign in.'
    Say ''
    Say "Log file (handy if something doesn't work): $log"
    Say 'To remove it, run Uninstall.cmd.'
}
catch {
    Say ''
    Say 'Install failed:' 'Red'
    Say $_.Exception.Message 'Red'
    exit 1
}
