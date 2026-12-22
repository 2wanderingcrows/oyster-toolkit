# Leanback Mode - build
#
# Compiles LeanbackMode.exe from the source next to this script with the C# compiler built into Windows.
# The installer on the website carries a copy that GitHub Actions built with this same script
# (scripts/build-tools.ps1), so every PC gets the same file. Install.ps1 runs this only when that
# copy isn't next to it, for example in a folder copied straight from the repository.
# -Strict fails instead of leaving out an optional part (the build on GitHub uses it).

param([Parameter(Mandatory = $true)][string]$Out, [switch]$Strict)
$ErrorActionPreference = 'Stop'
$here = Split-Path -Parent $MyInvocation.MyCommand.Path
$fw   = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
if (-not (Test-Path -LiteralPath (Join-Path $fw 'csc.exe'))) { $fw = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319' }
$csc  = Join-Path $fw 'csc.exe'
$wpf  = Join-Path $fw 'WPF'
if (Test-Path -LiteralPath $Out) { Remove-Item -LiteralPath $Out -Force }
New-Item -ItemType Directory -Force -Path (Split-Path -Parent $Out) | Out-Null

if (-not (Test-Path -LiteralPath $csc)) { throw "The C# compiler wasn't found at $csc (it's part of .NET Framework 4.x, built into Windows 10 and 11)." }
$source  = Join-Path $here 'LeanbackMode.cs'
$cscArgs = @('/nologo', '/target:winexe', '/optimize+', '/r:System.Windows.Forms.dll', '/r:System.Drawing.dll')
# Built twice: first plain, to draw the app's icon (--make-icon), then with that icon inside, so the
# Start menu, Windows search, the taskbar and Task Manager show it instead of a blank program icon.
$work = Join-Path (Split-Path -Parent $Out) 'build-temp'
New-Item -ItemType Directory -Force -Path $work | Out-Null
$plain = Join-Path $work 'LeanbackMode-noicon.exe'
$ico   = Join-Path $work 'leanback.ico'
try {
    $buildOutput = & $csc @cscArgs "/out:$plain" $source 2>&1
    if ($LASTEXITCODE -ne 0) { throw ("Building LeanbackMode.exe failed:`n" + (($buildOutput | Where-Object { $_ -match 'error' }) -join "`n")) }
    $iconArg = @()
    $p = Start-Process -FilePath $plain -ArgumentList '--make-icon', "`"$ico`"" -Wait -PassThru -WindowStyle Hidden
    if ($p.ExitCode -eq 0 -and (Test-Path -LiteralPath $ico)) { $iconArg = @("/win32icon:$ico") }
    elseif ($Strict) { throw "LeanbackMode.exe couldn't draw its icon (exit $($p.ExitCode))." }
    else { Write-Host '    could not draw the app icon; using the plain one' }
    $buildOutput = & $csc @cscArgs @iconArg "/out:$Out" $source 2>&1
    if ($LASTEXITCODE -ne 0 -or -not (Test-Path -LiteralPath $Out)) { throw ("Building LeanbackMode.exe failed:`n" + (($buildOutput | Where-Object { $_ -match 'error' }) -join "`n")) }
}
finally { Remove-Item -LiteralPath $work -Recurse -Force -ErrorAction SilentlyContinue }
