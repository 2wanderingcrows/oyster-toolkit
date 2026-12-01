# Sound Mixer - installer
#
# Builds SoundMixer.exe from SoundMixer.cs and Mixer.xaml using the C# compiler that is built into
# Windows, puts it in %LOCALAPPDATA%\SoundMixer, sets it to start when you sign in, and starts it.
# Nothing is downloaded and no admin rights are needed.
# Safe to run again: your settings.ini and the volumes it remembers are kept.

$ErrorActionPreference = 'Stop'
$AppName  = 'SoundMixer'
$here     = Split-Path -Parent $MyInvocation.MyCommand.Path
$source   = Join-Path $here 'SoundMixer.cs'
$layout   = Join-Path $here 'Mixer.xaml'
$target   = Join-Path $env:LOCALAPPDATA $AppName
$exe      = Join-Path $target "$AppName.exe"
$settings = Join-Path $target 'settings.ini'
$log      = Join-Path $target 'log.txt'
$runKey   = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run'
$quiet    = $env:WUT_QUIET -eq '1'
$fw       = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
if (-not (Test-Path -LiteralPath (Join-Path $fw 'csc.exe'))) { $fw = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319' }
$csc      = Join-Path $fw 'csc.exe'
$wpf      = Join-Path $fw 'WPF'

function Say([string]$Text, [string]$Color = 'Gray') { Write-Host $Text -ForegroundColor $Color }

try {
    Say ''
    Say 'Sound Mixer - install' 'Cyan'
    Say ''

    if (-not (Test-Path -LiteralPath $source) -or -not (Test-Path -LiteralPath $layout)) {
        throw "SoundMixer.cs or Mixer.xaml wasn't found next to this installer. Extract the whole zip to a folder first, then run Install.cmd from that folder."
    }
    if (-not (Test-Path -LiteralPath $csc)) { throw "The C# compiler wasn't found at $csc (it's part of .NET Framework 4.x, built into Windows 10 and 11)." }

    Say '1/4  Stopping any copy that is already running...'
    if (Test-Path -LiteralPath $exe) { Start-Process -FilePath $exe -ArgumentList '--exit' -WindowStyle Hidden -ErrorAction SilentlyContinue; Start-Sleep -Milliseconds 900 }
    Get-Process -Name $AppName -ErrorAction SilentlyContinue | Stop-Process -Force
    Start-Sleep -Milliseconds 300
    New-Item -ItemType Directory -Force -Path $target | Out-Null

    if (-not (Test-Path -LiteralPath $settings)) {
        $lines = @(
            '# Sound Mixer settings. The toolkit tray app edits this file; you can too. Changes apply within a second.',
            '# Shortcuts use key names joined with + (Ctrl, Alt, Shift, Win, then a key such as PageUp, End, M, F9). Leave one empty to turn it off.',
            'ShowTrayIcon=true',
            'ReplaceWindowsIcon=false',
            'ShowMic=true',
            'RememberVolumes=true',
            'ScrollOnTray=true',
            'MiddleClickMutes=true',
            'ScrollStep=2',
            'HotkeyStep=5',
            'AppVolumeUp=Ctrl+Alt+PageUp',
            'AppVolumeDown=Ctrl+Alt+PageDown',
            'AppMute=Ctrl+Alt+End',
            'NextOutput=Ctrl+Alt+Insert',
            'OpenMixer=',
            'ShowOsd=true',
            'PreferredOutputs='
        )
        [System.IO.File]::WriteAllLines($settings, $lines)
        Say '     Created settings.ini.'
    } else {
        Say '     Keeping your settings.ini.'
    }

    Say '2/4  Building it with the compiler built into Windows...'
    if (Test-Path -LiteralPath $exe) { Remove-Item -LiteralPath $exe -Force }
    $cscArgs = @('/nologo', '/target:winexe', '/optimize+', "/lib:$wpf",
                 '/r:PresentationFramework.dll', '/r:PresentationCore.dll', '/r:WindowsBase.dll', '/r:System.Xaml.dll',
                 '/r:System.Xml.dll', '/r:System.Windows.Forms.dll', '/r:System.Drawing.dll', '/r:System.Core.dll',
                 "/resource:$layout,Mixer.xaml", "/out:$exe", $source)
    $buildOutput = & $csc @cscArgs 2>&1
    if ($LASTEXITCODE -ne 0 -or -not (Test-Path -LiteralPath $exe)) {
        throw ("The build failed:`n" + (($buildOutput | Where-Object { $_ -match 'error' }) -join "`n"))
    }

    Say '3/4  Setting it to start automatically when you sign in...'
    $parked = Join-Path $env:LOCALAPPDATA 'WindowsUnlockedToolkit\turned-off\SoundMixer.run.txt'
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
        Say 'Done! Sound Mixer is running.' 'Green'
        Say ''
        Say 'Click the Sound Mixer icon (three little faders) in the tray to set the volume of each app.'
        Say 'Tip: Windows may hide new tray icons. Drag it from the ^ arrow onto the taskbar to keep it in view.'
        Say 'Ctrl+Alt+PageUp and PageDown change the volume of the app in front, Ctrl+Alt+End mutes it,'
        Say 'Ctrl+Alt+Insert switches to the next output.'
        Say ''
        Say "Settings: the toolkit tray app (Sound page), or $settings"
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
