# Window Tabs - installer
#
# Builds WindowTabs.exe from WindowTabs.cs using the C# compiler that is built into Windows, puts it in
# %LOCALAPPDATA%\WindowTabs, sets it to start when you sign in, and starts it.
# Nothing is downloaded and no admin rights are needed.
# Safe to run again: your settings.ini and saved groups are kept. Open groups come back after the update.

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

$AppName  = 'WindowTabs'
$here     = Split-Path -Parent $MyInvocation.MyCommand.Path
$source   = Join-Path $here 'WindowTabs.cs'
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
    Say 'Window Tabs - install' 'Cyan'
    Say ''

    if (-not (Test-Path -LiteralPath $source)) {
        throw "WindowTabs.cs wasn't found next to this installer. Extract the whole zip to a folder first, then run Install.cmd from that folder."
    }
    if (-not (Test-Path -LiteralPath $csc)) { throw "The C# compiler wasn't found at $csc (it's part of .NET Framework 4.x, built into Windows 10 and 11)." }

    Say '1/4  Stopping any copy that is already running (your tabs become windows for a moment)...'
    if (Test-Path -LiteralPath $exe) {
        Start-Process -FilePath $exe -ArgumentList '--exit' -WindowStyle Hidden -Wait -ErrorAction SilentlyContinue
    }
    if (Get-Process -Name $AppName -ErrorAction SilentlyContinue) {
        Get-Process -Name $AppName -ErrorAction SilentlyContinue | Stop-Process -Force
        Start-Sleep -Milliseconds 300
        # A copy stopped by force can leave tabs hidden; show them.
        if (Test-Path -LiteralPath $exe) { Start-Process -FilePath $exe -ArgumentList '--rescue' -WindowStyle Hidden -Wait -ErrorAction SilentlyContinue }
    }
    New-Item -ItemType Directory -Force -Path $target | Out-Null

    if (-not (Test-Path -LiteralPath $settings)) {
        $lines = @(
            '# Window Tabs settings. The toolkit tray app edits this file; you can too. Changes apply within a second.',
            '# DragToGroup: drop a window on the top of another to make tabs. HoldShift: only while Shift is held.',
            '# TopTabs: for windows that touch the top of the screen, show the tabs when you point at the top edge (Hover) or always (Always).',
            '# Exclude=<program name> keeps an app out of tabs (one line per app).',
            'DragToGroup=true',
            'HoldShift=true',
            'HoldShiftDefault=on',
            'CompactTabs=true',
            'CompactDefault=on',
            'DropDelayMs=0',
            'NextTab=Win+Alt+PageDown',
            'PrevTab=Win+Alt+PageUp',
            'TopTabs=Hover',
            'Theme=Auto',
            'Accent=Auto',
            'MaxTabWidth=220'
        )
        [System.IO.File]::WriteAllLines($settings, $lines)
        Say '     Created settings.ini.'
    } else {
        Say '     Keeping your settings and saved groups.'
        # 1.28: grouping needs Shift held by default. Older installers wrote HoldShift=false for everyone, so that
        # value says nothing about what the user wants: switch it once. HoldShiftDefault=on marks it done, so a
        # later choice to turn Shift off again is kept on every update after this one.
        $old = @(Get-Content -LiteralPath $settings -ErrorAction SilentlyContinue)
        if (-not ($old | Where-Object { $_ -match '^\s*HoldShiftDefault\s*=' })) {
            $new = @($old | ForEach-Object { if ($_ -match '^\s*HoldShift\s*=') { 'HoldShift=true' } else { $_ } })
            if (-not ($new | Where-Object { $_ -match '^\s*HoldShift\s*=' })) { $new += 'HoldShift=true' }
            $new += 'HoldShiftDefault=on'
            [System.IO.File]::WriteAllLines($settings, [string[]]$new)
            Say '     Grouping now needs Shift held while you drag (you can change this in the toolkit).'
        }
        # 1.31: compact tabs are the default. Older installers never wrote CompactTabs, so an off value only means
        # the old default: switch it on once. CompactDefault=on marks it done, so turning it off later is kept.
        $old = @(Get-Content -LiteralPath $settings -ErrorAction SilentlyContinue)
        if (-not ($old | Where-Object { $_ -match '^\s*CompactDefault\s*=' })) {
            $new = @($old | ForEach-Object { if ($_ -match '^\s*CompactTabs\s*=') { 'CompactTabs=true' } else { $_ } })
            if (-not ($new | Where-Object { $_ -match '^\s*CompactTabs\s*=' })) { $new += 'CompactTabs=true' }
            $new += 'CompactDefault=on'
            [System.IO.File]::WriteAllLines($settings, [string[]]$new)
            Say '     Tabs now tuck into a small bar on the window by default (Compact tabs, in the toolkit).'
        }
    }

    Say '2/4  Building it with the compiler built into Windows...'
    if (Test-Path -LiteralPath $exe) { Remove-Item -LiteralPath $exe -Force }
    $buildOutput = & $csc /nologo /target:winexe /optimize+ /r:System.Windows.Forms.dll /r:System.Drawing.dll "/out:$exe" $source 2>&1
    if ($LASTEXITCODE -ne 0 -or -not (Test-Path -LiteralPath $exe)) {
        throw ("The build failed:`n" + (($buildOutput | Where-Object { $_ -match 'error' }) -join "`n"))
    }

    Say '3/4  Setting it to start automatically when you sign in...'
    $parked = Join-Path $env:LOCALAPPDATA 'OysterToolkit\turned-off\WindowTabs.run.txt'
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
        Say 'Done! Window Tabs is running.' 'Green'
        Say ''
        Say 'Drag a window by its title bar onto the top of another window, wait a moment until it lights up,'
        Say 'and let go. They are now tabs. Pull a tab down off the row to take it out again.'
        Say 'Win+Alt+PageUp and Win+Alt+PageDown switch tabs. Right-click a tab to save the group.'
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
