# Scans files with Microsoft Defender on the build machine, so a tool's app that Defender would flag is
# caught here, before anyone downloads it.
#
#   ./scripts/defender-scan.ps1 -Path bin, dist\OysterToolkitSetup.exe
#
# It fetches the newest definitions, then runs a custom scan (MpCmdRun -Scan -ScanType 3) on each path with
# -DisableRemediation, so nothing is quarantined or changed. A detection fails the build and names it.
# What it can't catch: Defender's cloud machine learning on a user's PC (the "!ml" detections) also
# weighs how new and rare a file is and how it behaves when it runs. A clean scan here lowers the odds,
# it doesn't rule those out. Signing and a false-positive report cover the rest.
# This only reads: it never changes Defender's settings on any PC (see CLAUDE.md).

param([Parameter(Mandatory = $true)][string[]]$Path)
$ErrorActionPreference = 'Stop'
$mp = Join-Path $env:ProgramFiles 'Windows Defender\MpCmdRun.exe'
if (-not (Test-Path -LiteralPath $mp)) { Write-Host "::error::Microsoft Defender's scanner isn't on this machine ($mp), so nothing was scanned"; exit 1 }
& $mp -SignatureUpdate | Out-Host
try {
    $st = Get-MpComputerStatus
    Write-Host ("Defender engine {0}, definitions {1} ({2})" -f $st.AMEngineVersion, $st.AntivirusSignatureVersion, $st.AntivirusSignatureLastUpdated)
} catch { Write-Host "Defender status not readable: $($_.Exception.Message)" }
$bad = 0
foreach ($p in $Path) {
    $full = (Resolve-Path -LiteralPath $p).Path
    $out = & $mp -Scan -ScanType 3 -File $full -DisableRemediation 2>&1
    $code = $LASTEXITCODE
    $out | Out-Host
    if ($code -eq 0) { Write-Host "clean  $full" }
    elseif ($code -eq 2) { Write-Host "::error::Microsoft Defender flagged something in $full (see the lines above)"; $bad++ }
    else { Write-Host "::error::The Defender scan of $full didn't finish (MpCmdRun exit $code)"; $bad++ }
}
if ($bad) { exit 1 }
