# Focus Guard - installer
#
# Builds FocusGuard.exe from FocusGuard.cs using the C# compiler that is built into Windows, puts it in
# %LOCALAPPDATA%\FocusGuard, sets it to start when you sign in, and starts it.
# Nothing is downloaded and no admin rights are needed.
# Safe to run again: your settings.ini is kept.

$ErrorActionPreference = 'Stop'
$AppName  = 'FocusGuard'
$here     = Split-Path -Parent $MyInvocation.MyCommand.Path
$source   = Join-Path $here 'FocusGuard.cs'
$target   = Join-Path $env:LOCALAPPDATA $AppName
$exe      = Join-Path $target "$AppName.exe"
$settings = Join-Path $target 'settings.ini'
$log      = Join-Path $target 'log.txt'
$runKey   = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run'
if (-not (Test-Path -LiteralPath $runKey)) { New-Item -Path $runKey -Force | Out-Null }   # missing on a brand-new Windows account
$csc      = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path -LiteralPath $csc)) { $csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\csc.exe' }
$wpf      = Join-Path (Split-Path -Parent $csc) 'WPF'   # Windows' accessibility interface (UI Automation) lives here

function Say([string]$Text, [string]$Color = 'Gray') { Write-Host $Text -ForegroundColor $Color }

try {
    Say ''
    Say 'Focus Guard - install' 'Cyan'
    Say ''

    if (-not (Test-Path -LiteralPath $source)) {
        throw "FocusGuard.cs wasn't found next to this installer. Extract the whole zip to a folder first, then run Install.cmd from that folder."
    }
    if (-not (Test-Path -LiteralPath $csc)) { throw "The C# compiler wasn't found at $csc (it's part of .NET Framework 4.x, built into Windows 10 and 11)." }

    Say '1/4  Stopping any copy that is already running...'
    if (Test-Path -LiteralPath $exe) { Start-Process -FilePath $exe -ArgumentList '--exit' -WindowStyle Hidden -ErrorAction SilentlyContinue; Start-Sleep -Milliseconds 1500 }
    Get-Process -Name $AppName -ErrorAction SilentlyContinue | Stop-Process -Force
    Start-Sleep -Milliseconds 300
    New-Item -ItemType Directory -Force -Path $target | Out-Null

    if (-not (Test-Path -LiteralPath $settings)) {
        $lines = @(
            '# Focus Guard settings. The toolkit tray app edits this file; you can too. Changes apply within a second.',
            '#',
            '# How long after your last keystroke counts as typing (seconds).',
            'TypingSeconds=2',
            '# Flash the taskbar button of a window that was held back.',
            'Flash=true',
            '#',
            '# Apps that may always come to the front:  Allow=<process name>   (without .exe, see Task Manager > Details)',
            '# Apps that never come to the front by themselves, even when you are not typing:  Never=<process name>',
            '#',
            '# Hold back windows that jump in front while you type.',
            'GuardTyping=true',
            '# The focus mode you are in: Mode=off, or a mode from modes.ini (the tray app writes both).',
            '# A soft chime when a work period or a break starts.',
            'Sound=true',
            'Log=true'
        )
        [System.IO.File]::WriteAllLines($settings, $lines)
        Say '     Created settings.ini.'
    } else {
        Say '     Keeping your settings.ini.'
    }

    Say '2/4  Building it with the compiler built into Windows...'
    if (Test-Path -LiteralPath $exe) { Remove-Item -LiteralPath $exe -Force }
    $buildOutput = & $csc /nologo /target:winexe /optimize+ "/lib:$wpf" /r:UIAutomationClient.dll /r:UIAutomationTypes.dll /r:WindowsBase.dll /r:System.Windows.Forms.dll /r:System.Drawing.dll "/out:$exe" $source 2>&1
    if ($LASTEXITCODE -ne 0 -or -not (Test-Path -LiteralPath $exe)) {
        throw ("The build failed:`n" + (($buildOutput | Where-Object { $_ -match 'error' }) -join "`n"))
    }

    # The block lists that come with it. Your own lists and your changes to these stay in lists\, untouched.
    $presets = Join-Path $here 'presets'
    if (Test-Path -LiteralPath $presets) {
        $dest = Join-Path $target 'presets'
        if (Test-Path -LiteralPath $dest) { Remove-Item -LiteralPath $dest -Recurse -Force }
        Copy-Item -LiteralPath $presets -Destination $dest -Recurse -Force
    }

    Say '3/4  Setting it to start automatically when you sign in...'
    # If you turned Focus Guard off in the toolkit, leave it off.
    $parked = Join-Path $env:LOCALAPPDATA 'OysterToolkit\turned-off\FocusGuard.run.txt'
    if (Test-Path -LiteralPath $parked) {
        [System.IO.File]::WriteAllText($parked, '"' + $exe + '"')
        Say '     It is turned off in the toolkit, so it stays off. Turn it on from the toolkit when you want it.'
    } else {
        Set-ItemProperty -Path $runKey -Name $AppName -Value ('"' + $exe + '"')
    }

    Say '4/4  Starting it...'
    if (-not (Test-Path -LiteralPath $parked)) {
        Start-Process -FilePath $exe
        Start-Sleep -Seconds 2
    }

    Say ''
    if ((Test-Path -LiteralPath $parked) -or (Get-Process -Name $AppName -ErrorAction SilentlyContinue)) {
        Say 'Done! Focus Guard is running.' 'Green'
        Say ''
        Say 'Windows that open by themselves while you type now wait behind yours, with a flashing taskbar button.'
        Say 'Start a focus session or a Pomodoro, and pick what it blocks, on the Focus Guard page of the toolkit tray app,'
        Say "or edit $settings"
        Say ''
        Say "Log file (handy if something doesn't work): $log"
        Say 'To remove it, run Uninstall.cmd.'
    }
    else {
        Say "It was built, but it didn't stay running." 'Yellow'
        Say 'If Windows Security showed a "blocked" message, Smart App Control or antivirus stopped it.'
        Say "The log may explain more: $log"
    }
}
catch {
    Say ''
    Say 'Install failed:' 'Red'
    Say $_.Exception.Message 'Red'
    exit 1
}
