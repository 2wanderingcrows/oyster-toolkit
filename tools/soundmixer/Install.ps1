# Sound Mixer - installer
#
# Builds SoundMixer.exe from SoundMixer.cs and Mixer.xaml using the C# compiler that is built into
# Windows, puts it in %LOCALAPPDATA%\SoundMixer, sets it to start when you sign in, and starts it.
# Nothing is downloaded and no admin rights are needed.
# Safe to run again: your settings.ini and the volumes it remembers are kept.
# Mic Mute is part of Sound Mixer now: if the old Mic Mute tool is on this PC, its shortcut and
# settings move into Sound Mixer's settings.ini and the old tool is removed.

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
            $inner = $sets + "& '" + $MyInvocation.MyCommand.Path.Replace("'", "''") + "'"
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

$AppName  = 'SoundMixer'
$here     = Split-Path -Parent $MyInvocation.MyCommand.Path
$source   = Join-Path $here 'SoundMixer.cs'
$layout   = Join-Path $here 'Mixer.xaml'
$target   = Join-Path $env:LOCALAPPDATA $AppName
$exe      = Join-Path $target "$AppName.exe"
$settings = Join-Path $target 'settings.ini'
$log      = Join-Path $target 'log.txt'
$runKey   = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run'
if (-not (Test-Path -LiteralPath $runKey)) { New-Item -Path $runKey -Force | Out-Null }   # missing on a brand-new Windows account
$quiet    = $env:OYSTER_QUIET -eq '1'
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
            'VolumeSound=true',
            'PreferredOutputs=',
            '# The microphone: one shortcut mutes every microphone in every app. MicMode: Toggle or HoldToTalk.',
            'MicHotkey=Ctrl+Alt+M',
            'MicMode=Toggle',
            'MicIndicator=true',
            'MicIndicatorPlace=Top',
            'MicSound=true',
            'MicTrayIcon=false',
            'MicStartMuted=false',
            '# The media card at the top of the mixer, and its hover glow (GlowStyle: Shift, Accent, Sunset, Ocean or White).',
            'MediaCard=true',
            'MediaGlow=true'
        )
        [System.IO.File]::WriteAllLines($settings, $lines)
        Say '     Created settings.ini.'
    } else {
        Say '     Keeping your settings.ini.'
    }

    # Mic Mute used to be a tool of its own. Bring its settings over, then stop it and remove it.
    # The microphone stays muted or on as it was.
    $oldDir = Join-Path $env:LOCALAPPDATA 'MicMute'
    $oldExe = Join-Path $oldDir 'MicMute.exe'
    $oldParked = Join-Path $env:LOCALAPPDATA 'OysterToolkit\turned-off\MicMute.run.txt'
    $oldRun = $null
    try { $oldRun = (Get-ItemProperty -Path $runKey -Name 'MicMute' -ErrorAction Stop).MicMute } catch { }
    if ((Test-Path -LiteralPath $oldDir) -or $oldRun -or (Test-Path -LiteralPath $oldParked)) {
        Say '     Moving Mic Mute into Sound Mixer...'
        $old = @{}
        $oldSettings = Join-Path $oldDir 'settings.ini'
        if (Test-Path -LiteralPath $oldSettings) {
            foreach ($line in [System.IO.File]::ReadAllLines($oldSettings)) {
                $t = $line.Trim()
                $i = $t.IndexOf('=')
                if ($t.StartsWith('#') -or $i -le 0) { continue }
                $old[$t.Substring(0, $i).Trim()] = $t.Substring($i + 1).Trim()
            }
        }
        $map = [ordered]@{ 'Hotkey' = 'MicHotkey'; 'Mode' = 'MicMode'; 'Indicator' = 'MicIndicator'; 'IndicatorPlace' = 'MicIndicatorPlace';
                           'Sound' = 'MicSound'; 'ShowTrayIcon' = 'MicTrayIcon'; 'StartMuted' = 'MicStartMuted' }
        $carry = [ordered]@{}
        foreach ($k in $map.Keys) { if ($old.ContainsKey($k)) { $carry[$map[$k]] = $old[$k] } }
        if (Test-Path -LiteralPath $oldParked) {
            # It was turned off in the toolkit: keep the shortcut, pill and icon off.
            $carry['MicHotkey'] = ''
            $carry['MicIndicator'] = 'false'
            $carry['MicTrayIcon'] = 'false'
        }
        $lines = [System.Collections.Generic.List[string]]::new()
        $lines.AddRange([System.IO.File]::ReadAllLines($settings))
        foreach ($k in $carry.Keys) {
            $found = $false
            for ($n = 0; $n -lt $lines.Count; $n++) {
                $t = $lines[$n].Trim()
                if ($t.StartsWith($k + '=')) { $lines[$n] = $k + '=' + $carry[$k]; $found = $true; break }
            }
            if (-not $found) { $lines.Add($k + '=' + $carry[$k]) }
        }
        [System.IO.File]::WriteAllLines($settings, $lines.ToArray())
        Say '     Your Mic Mute shortcut and settings are in Sound Mixer now.'

        if (Test-Path -LiteralPath $oldExe) { Start-Process -FilePath $oldExe -ArgumentList '--exit' -WindowStyle Hidden -ErrorAction SilentlyContinue; Start-Sleep -Milliseconds 800 }
        Get-Process -Name 'MicMute' -ErrorAction SilentlyContinue | Stop-Process -Force
        Remove-ItemProperty -Path $runKey -Name 'MicMute' -ErrorAction SilentlyContinue
        Remove-Item -LiteralPath $oldParked -Force -ErrorAction SilentlyContinue
        Start-Sleep -Milliseconds 300
        Remove-Item -LiteralPath $oldDir -Recurse -Force -ErrorAction SilentlyContinue
        Remove-Item -LiteralPath (Join-Path $env:LOCALAPPDATA 'OysterToolkit\micmute') -Recurse -Force -ErrorAction SilentlyContinue
        $versions = Join-Path $env:LOCALAPPDATA 'OysterToolkit\installed.ini'
        if (Test-Path -LiteralPath $versions) {
            $kept = @([System.IO.File]::ReadAllLines($versions) | Where-Object { -not $_.Trim().StartsWith('micmute=') })
            [System.IO.File]::WriteAllLines($versions, [string[]]$kept)
        }
        Say '     Removed the old Mic Mute.'
    }

    # 1.6: the microphone has a mute button in the mixer now, so its separate tray icon goes off once.
    # Turning it back on in the toolkit sticks, because this runs only once per PC.
    $micTrayDone = Join-Path $target 'mic-tray-off.done'
    if (-not (Test-Path -LiteralPath $micTrayDone)) {
        $lines = [System.IO.File]::ReadAllLines($settings)
        for ($n = 0; $n -lt $lines.Length; $n++) {
            if ($lines[$n].Trim().StartsWith('MicTrayIcon=')) { $lines[$n] = 'MicTrayIcon=false' }
        }
        [System.IO.File]::WriteAllLines($settings, $lines)
        [System.IO.File]::WriteAllText($micTrayDone, '')
    }

    # 1.24: the media card's glow uses the look you chose for Media Tab Jump's glow. Brought over once.
    $glowDone = Join-Path $target 'media-glow.done'
    if (-not (Test-Path -LiteralPath $glowDone)) {
        $mtj = Join-Path $env:LOCALAPPDATA 'MediaTabJump'
        $mtjSettings = Join-Path $mtj 'settings.ini'
        $carry = [ordered]@{}
        if (Test-Path -LiteralPath $mtjSettings) {
            foreach ($line in [System.IO.File]::ReadAllLines($mtjSettings)) {
                $t = $line.Trim()
                $i = $t.IndexOf('=')
                if ($t.StartsWith('#') -or $i -le 0) { continue }
                $k = $t.Substring(0, $i).Trim()
                if (@('GlowStyle', 'GlowColor', 'GlowBrightness', 'GlowSize') -contains $k) { $carry[$k] = $t.Substring($i + 1).Trim() }
            }
        }
        if (Test-Path -LiteralPath (Join-Path $mtj 'glow-off.txt')) { $carry['MediaGlow'] = 'false' }
        if ($carry.Count -gt 0) {
            $lines = [System.Collections.Generic.List[string]]::new()
            $lines.AddRange([System.IO.File]::ReadAllLines($settings))
            foreach ($k in $carry.Keys) {
                $found = $false
                for ($n = 0; $n -lt $lines.Count; $n++) {
                    if ($lines[$n].Trim().StartsWith($k + '=')) { $lines[$n] = $k + '=' + $carry[$k]; $found = $true; break }
                }
                if (-not $found) { $lines.Add($k + '=' + $carry[$k]) }
            }
            [System.IO.File]::WriteAllLines($settings, $lines.ToArray())
            Say '     The media card glow uses your Media Tab Jump glow settings.'
        }
        [System.IO.File]::WriteAllText($glowDone, '')
    }

    Say '2/4  Building it with the compiler built into Windows...'
    if (Test-Path -LiteralPath $exe) { Remove-Item -LiteralPath $exe -Force }
    # The app's own icon, built into SoundMixer.exe so Windows search and the Start menu show Sound Mixer's
    # glyph instead of a blank program. It's drawn by the toolkit's icon set inside SoundMixer.cs (the
    # oyster-glyphs block), compiled on its own into a tiny helper that writes the .ico and is then deleted.
    $iconArg = @()
    $ico = Join-Path $target 'SoundMixer.ico'
    $iconDir = Join-Path $env:TEMP ('SoundMixerIcon-' + [guid]::NewGuid().ToString('N'))
    try {
        $text = [System.IO.File]::ReadAllText($source)
        $from = $text.IndexOf('// <oyster-glyphs>')
        $to = $text.IndexOf('// </oyster-glyphs>')
        if ($from -lt 0 -or $to -le $from) { throw 'no icon set in SoundMixer.cs' }
        New-Item -ItemType Directory -Force -Path $iconDir | Out-Null
        $iconCs = Join-Path $iconDir 'MakeIcon.cs'
        $iconExe = Join-Path $iconDir 'MakeIcon.exe'
        $main = 'static class MakeIcon { static int Main(string[] a) { OysterGlyphs.WriteIco(a[0], delegate(int s) { return OysterGlyphs.Draw("soundmixer", s, null, false); }); return 0; } }'
        [System.IO.File]::WriteAllText($iconCs, $text.Substring($from, $to - $from) + "`r`n" + $main)
        $null = & $csc /nologo /target:exe /optimize+ /r:System.Drawing.dll "/out:$iconExe" $iconCs 2>&1
        if ($LASTEXITCODE -ne 0) { throw 'the icon helper did not build' }
        $p = Start-Process -FilePath $iconExe -ArgumentList "`"$ico`"" -Wait -PassThru -WindowStyle Hidden
        if ($p.ExitCode -eq 0 -and (Test-Path -LiteralPath $ico)) { $iconArg = @("/win32icon:$ico") }
    } catch { Say '     Could not draw the app icon; using the plain one.' 'Yellow' }
    Remove-Item -LiteralPath $iconDir -Recurse -Force -ErrorAction SilentlyContinue
    $cscArgs = @('/nologo', '/target:winexe', '/optimize+', "/lib:$wpf",
                 '/r:PresentationFramework.dll', '/r:PresentationCore.dll', '/r:WindowsBase.dll', '/r:System.Xaml.dll',
                 '/r:System.Xml.dll', '/r:System.Windows.Forms.dll', '/r:System.Drawing.dll', '/r:System.Core.dll',
                 "/resource:$layout,Mixer.xaml", "/out:$exe") + $iconArg
    # First with Windows' media controls (the media card); if this PC can't build that part, without it,
    # so everything else still works and the card just doesn't show.
    $meta = Join-Path $env:WINDIR 'System32\WinMetadata'
    $winrt = @((Join-Path $fw 'System.Runtime.dll'), (Join-Path $fw 'System.Runtime.InteropServices.WindowsRuntime.dll'),
               (Join-Path $fw 'System.Threading.Tasks.dll'), (Join-Path $meta 'Windows.Foundation.winmd'),
               (Join-Path $meta 'Windows.Media.winmd'), (Join-Path $meta 'Windows.Storage.winmd'))
    $built = $false
    if (@($winrt | Where-Object { -not (Test-Path -LiteralPath $_) }).Count -eq 0) {
        $mediaArgs = $cscArgs + @('/define:MEDIACARD') + @($winrt | ForEach-Object { "/r:$_" }) + @($source)
        $buildOutput = & $csc @mediaArgs 2>&1
        $built = ($LASTEXITCODE -eq 0) -and (Test-Path -LiteralPath $exe)
        if (-not $built) { Say '     Building without the media card (this PC is missing part of Windows'' media controls).' 'Yellow' }
    }
    if (-not $built) {
        if (Test-Path -LiteralPath $exe) { Remove-Item -LiteralPath $exe -Force }
        $plainArgs = $cscArgs + @($source)
        $buildOutput = & $csc @plainArgs 2>&1
        if ($LASTEXITCODE -ne 0 -or -not (Test-Path -LiteralPath $exe)) {
            throw ("The build failed:`n" + (($buildOutput | Where-Object { $_ -match 'error' }) -join "`n"))
        }
    }

    Say '3/4  Setting it to start automatically when you sign in...'
    $parked = Join-Path $env:LOCALAPPDATA 'OysterToolkit\turned-off\SoundMixer.run.txt'
    if (Test-Path -LiteralPath $parked) {
        [System.IO.File]::WriteAllText($parked, '"' + $exe + '"')
        Say '     It is turned off in the toolkit, so it stays off. Turn it on from the toolkit when you want it.'
    } else {
        Set-ItemProperty -Path $runKey -Name $AppName -Value ('"' + $exe + '"')
    }

    # In the Start menu, so Windows search finds it, with its icon, as "Sound Mixer" or "soundmixer".
    # Opening it there opens the mixer (or starts Sound Mixer with the mixer open).
    try {
        $menuLink = Join-Path ([Environment]::GetFolderPath('Programs')) 'Sound Mixer.lnk'
        $lnk = (New-Object -ComObject WScript.Shell).CreateShortcut($menuLink)
        $lnk.TargetPath = $exe
        $lnk.Arguments = '--open'
        $lnk.WorkingDirectory = $target
        $lnk.IconLocation = "$exe,0"
        $lnk.Description = 'Set the volume of each app'
        $lnk.Save()
    } catch { Say '     Could not add it to the Start menu.' 'Yellow' }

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
        Say 'Ctrl+Alt+Insert switches to the next output. Ctrl+Alt+M mutes your microphone in every app'
        Say '(the toolkit tray app shows your shortcuts if you changed them).'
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
