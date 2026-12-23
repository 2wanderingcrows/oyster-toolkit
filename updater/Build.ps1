# Oyster Toolkit updates - build
#
# Compiles OysterUpdater.exe (the small updater for tools installed without the tray app) from
# OysterUpdater.cs with the C# compiler built into Windows, twice: once to draw its icon (--make-icon),
# then with the icon inside. GitHub Actions runs this (scripts/build-tools.ps1) and the installer
# carries the result. The installer builds it the same way itself only when it carries no copy.

param([Parameter(Mandatory = $true)][string]$Out, [switch]$Strict)
$ErrorActionPreference = 'Stop'
$here = Split-Path -Parent $MyInvocation.MyCommand.Path
$fw   = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
if (-not (Test-Path -LiteralPath (Join-Path $fw 'csc.exe'))) { $fw = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319' }
$csc  = Join-Path $fw 'csc.exe'
if (-not (Test-Path -LiteralPath $csc)) { throw "The C# compiler wasn't found at $csc (it's part of .NET Framework 4.x, built into Windows 10 and 11)." }
if (Test-Path -LiteralPath $Out) { Remove-Item -LiteralPath $Out -Force }
New-Item -ItemType Directory -Force -Path (Split-Path -Parent $Out) | Out-Null
$source  = Join-Path $here 'OysterUpdater.cs'
$cscArgs = @('/nologo', '/target:winexe', '/optimize+', ('/lib:' + (Join-Path $fw 'WPF')),
             '/r:PresentationFramework.dll', '/r:PresentationCore.dll', '/r:WindowsBase.dll', '/r:System.Xaml.dll',
             '/r:System.Xml.dll', '/r:System.Windows.Forms.dll', '/r:System.Drawing.dll')
$work = Join-Path (Split-Path -Parent $Out) 'build-temp'
New-Item -ItemType Directory -Force -Path $work | Out-Null
$plain = Join-Path $work 'OysterUpdater-noicon.exe'
$ico   = Join-Path $work 'updater.ico'
try {
    $buildOutput = & $csc @cscArgs "/out:$plain" $source 2>&1
    if ($LASTEXITCODE -ne 0) { throw ("Building OysterUpdater.exe failed:`n" + (($buildOutput | Where-Object { $_ -match 'error' }) -join "`n")) }
    $iconArg = @()
    $p = Start-Process -FilePath $plain -ArgumentList '--make-icon', "`"$ico`"" -Wait -PassThru -WindowStyle Hidden
    if ($p.ExitCode -eq 0 -and (Test-Path -LiteralPath $ico)) { $iconArg = @("/win32icon:$ico") }
    elseif ($Strict) { throw "OysterUpdater.exe couldn't draw its icon (exit $($p.ExitCode))." }
    $buildOutput = & $csc @cscArgs @iconArg "/out:$Out" $source 2>&1
    if ($LASTEXITCODE -ne 0 -or -not (Test-Path -LiteralPath $Out)) { throw ("Building OysterUpdater.exe failed:`n" + (($buildOutput | Where-Object { $_ -match 'error' }) -join "`n")) }
}
finally { Remove-Item -LiteralPath $work -Recurse -Force -ErrorAction SilentlyContinue }
