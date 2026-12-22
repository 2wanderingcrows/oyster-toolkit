# Startup Minimizer - build
#
# Compiles StartupMinimizer.exe from the source next to this script with the C# compiler built into Windows.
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

$code = [System.IO.File]::ReadAllText((Join-Path $here 'StartupMinimizer.cs'))
Add-Type -TypeDefinition $code -Language CSharp -OutputAssembly $Out -OutputType WindowsApplication -IgnoreWarnings
if (-not (Test-Path -LiteralPath $Out)) { throw 'The build finished but StartupMinimizer.exe was not created.' }
