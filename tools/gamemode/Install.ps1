# Game Mode - installer
#
# Builds GameMode.exe from GameMode.cs using the C# compiler that is built into Windows, puts it in
# %LOCALAPPDATA%\GameMode, sets it to start when you sign in, and starts it.
# Nothing is downloaded and no admin rights are needed.
# Safe to run again: your settings.ini and modes.ini are kept, and anything a mode had paused is woken first.

$ErrorActionPreference = 'Stop'
$AppName  = 'GameMode'
$here     = Split-Path -Parent $MyInvocation.MyCommand.Path
$source   = Join-Path $here 'GameMode.cs'
$target   = Join-Path $env:LOCALAPPDATA $AppName
$exe      = Join-Path $target "$AppName.exe"
$settings = Join-Path $target 'settings.ini'
$log      = Join-Path $target 'log.txt'
$runKey   = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run'
if (-not (Test-Path -LiteralPath $runKey)) { New-Item -Path $runKey -Force | Out-Null }   # missing on a brand-new Windows account
$csc      = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path -LiteralPath $csc)) { $csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\csc.exe' }

function Say([string]$Text, [string]$Color = 'Gray') { Write-Host $Text -ForegroundColor $Color }

try {
    Say ''
    Say 'Game Mode - install' 'Cyan'
    Say ''

    if (-not (Test-Path -LiteralPath $source)) {
        throw "GameMode.cs wasn't found next to this installer. Extract the whole zip to a folder first, then run Install.cmd from that folder."
    }
    if (-not (Test-Path -LiteralPath $csc)) { throw "The C# compiler wasn't found at $csc (it's part of .NET Framework 4.x, built into Windows 10 and 11)." }

    Say '1/4  Stopping any copy that is already running (anything it paused wakes up)...'
    if (Test-Path -LiteralPath $exe) { Start-Process -FilePath $exe -ArgumentList '--exit' -WindowStyle Hidden -ErrorAction SilentlyContinue; Start-Sleep -Milliseconds 2500 }
    Get-Process -Name $AppName -ErrorAction SilentlyContinue | Stop-Process -Force
    Start-Sleep -Milliseconds 300
    New-Item -ItemType Directory -Force -Path $target | Out-Null

    if (-not (Test-Path -LiteralPath $settings)) {
        $lines = @(
            '# Game Mode settings. The toolkit tray app edits this file; you can too. Changes apply within a second.',
            '# Hotkey: turns HotkeyMode on and off. The modes and their apps are in modes.ini.',
            'Hotkey=Ctrl+Alt+G',
            'HotkeyMode=Gaming',
            '# Wake a paused app as soon as you switch to it.',
            'WakeOnSwitch=true',
            '# A short note at the top of the screen when a mode turns on or off.',
            'Indicator=true'
        )
        [System.IO.File]::WriteAllLines($settings, $lines)
        Say '     Created settings.ini (shortcut: Ctrl+Alt+G).'
    } else {
        Say '     Keeping your settings.ini and modes.ini.'
    }

    Say '2/4  Building it with the compiler built into Windows...'
    if (Test-Path -LiteralPath $exe) { Remove-Item -LiteralPath $exe -Force }
    $buildOutput = & $csc /nologo /target:winexe /optimize+ /r:System.Windows.Forms.dll /r:System.Drawing.dll "/out:$exe" $source 2>&1
    if ($LASTEXITCODE -ne 0 -or -not (Test-Path -LiteralPath $exe)) {
        throw ("The build failed:`n" + (($buildOutput | Where-Object { $_ -match 'error' }) -join "`n"))
    }
    # If an older copy was stopped while a mode was on, wake whatever it left paused.
    Start-Process -FilePath $exe -ArgumentList '--recover' -WindowStyle Hidden -Wait -ErrorAction SilentlyContinue

    Say '3/4  Setting it to start automatically when you sign in...'
    $parked = Join-Path $env:LOCALAPPDATA 'OysterToolkit\turned-off\GameMode.run.txt'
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
        Say 'Done! Game Mode is running.' 'Green'
        Say ''
        Say 'Press Ctrl+Alt+G to turn the Gaming mode on and off. Nothing is paused until you do.'
        Say 'Pick modes, apps and shortcuts in the toolkit tray app (Game Mode page),'
        Say "or edit modes.ini in $target"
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
