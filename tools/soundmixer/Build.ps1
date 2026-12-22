# Sound Mixer - build
#
# Compiles SoundMixer.exe from the source next to this script with the C# compiler built into Windows.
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
$source  = Join-Path $here 'SoundMixer.cs'
$layout  = Join-Path $here 'Mixer.xaml'
# The app's own icon, built into SoundMixer.exe so Windows search and the Start menu show Sound Mixer's
# glyph instead of a blank program. It's drawn by the toolkit's icon set inside SoundMixer.cs (the
# oyster-glyphs block), compiled on its own into a tiny helper that writes the .ico; both are then deleted.
$iconArg = @()
$iconDir = Join-Path (Split-Path -Parent $Out) 'build-temp'
$ico = Join-Path $iconDir 'SoundMixer.ico'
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
    else { throw "the icon helper failed (exit $($p.ExitCode))" }
} catch {
    if ($Strict) { Remove-Item -LiteralPath $iconDir -Recurse -Force -ErrorAction SilentlyContinue; throw "Sound Mixer couldn't draw its icon: $($_.Exception.Message)" }
    Write-Host '     Could not draw the app icon; using the plain one.' -ForegroundColor Yellow
}
$cscArgs = @('/nologo', '/target:winexe', '/optimize+', "/lib:$wpf",
             '/r:PresentationFramework.dll', '/r:PresentationCore.dll', '/r:WindowsBase.dll', '/r:System.Xaml.dll',
             '/r:System.Xml.dll', '/r:System.Windows.Forms.dll', '/r:System.Drawing.dll', '/r:System.Core.dll',
             "/resource:$layout,Mixer.xaml", "/out:$Out") + $iconArg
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
    $built = ($LASTEXITCODE -eq 0) -and (Test-Path -LiteralPath $Out)
}
if (-not $built) {
    if ($Strict) { throw ("Sound Mixer didn't build with the media card:`n" + (($buildOutput | Where-Object { $_ -match 'error' }) -join "`n")) }
    Write-Host '     Building without the media card (this PC is missing part of Windows'' media controls).' -ForegroundColor Yellow
    if (Test-Path -LiteralPath $Out) { Remove-Item -LiteralPath $Out -Force }
    $plainArgs = $cscArgs + @($source)
    $buildOutput = & $csc @plainArgs 2>&1
    if ($LASTEXITCODE -ne 0 -or -not (Test-Path -LiteralPath $Out)) {
        throw ("The build failed:`n" + (($buildOutput | Where-Object { $_ -match 'error' }) -join "`n"))
    }
}
Remove-Item -LiteralPath $iconDir -Recurse -Force -ErrorAction SilentlyContinue
