# Media Tab Jump - build
#
# Compiles MediaTabJump.exe from the source next to this script with the C# compiler built into Windows.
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

$source = Join-Path $here 'MediaTabJump.cs'
# First with Windows' media controls (media keys, pause on headphones); if this PC can't build
# that part, without it, so the tab jump still works.
$meta = Join-Path $env:WINDIR 'System32\WinMetadata'
$refs = @((Join-Path $fw 'System.Runtime.dll'),
          (Join-Path $fw 'System.Runtime.InteropServices.WindowsRuntime.dll'), (Join-Path $fw 'System.Threading.Tasks.dll'),
          (Join-Path $meta 'Windows.Foundation.winmd'), (Join-Path $meta 'Windows.Media.winmd'))
$built = $false
$buildOutput = @()
if ((Test-Path -LiteralPath $csc) -and (Test-Path -LiteralPath (Join-Path $meta 'Windows.Media.winmd'))) {
    $cscArgs = @('/nologo', '/target:winexe', '/optimize+', '/define:MEDIAKEYS')
    foreach ($r in $refs) { if (Test-Path -LiteralPath $r) { $cscArgs += "/r:$r" } }
    $cscArgs += "/out:$Out"
    $cscArgs += $source
    $buildOutput = & $csc @cscArgs 2>&1
    $built = ($LASTEXITCODE -eq 0) -and (Test-Path -LiteralPath $Out)
}
if (-not $built) {
    if ($Strict) { throw ("Media Tab Jump didn't build with media keys:`n" + (($buildOutput | Where-Object { $_ -match 'error' }) -join "`n")) }
    Write-Host '     Building without media keys (this PC is missing part of Windows'' media controls).' -ForegroundColor Yellow
    if (Test-Path -LiteralPath $Out) { Remove-Item -LiteralPath $Out -Force }
    $code = [System.IO.File]::ReadAllText($source)
    Add-Type -TypeDefinition $code -Language CSharp -OutputAssembly $Out -OutputType WindowsApplication -IgnoreWarnings
}
if (-not (Test-Path -LiteralPath $Out)) { throw 'The build finished but MediaTabJump.exe was not created.' }
