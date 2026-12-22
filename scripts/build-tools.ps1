# Builds every tool's app once, so the installer can carry the same files to every PC.
#
#   python scripts/build.py --stage <stage>       (the tool folders exactly as the installer packs them)
#   ./scripts/build-tools.ps1 -Stage <stage> -Out <bin>
#   python scripts/build.py --binaries <bin>      (packs <bin>\<id>\<App>.exe into the installer)
#
# Each tool's own Build.ps1 does the compiling, the same script its Install.ps1 falls back to when it
# finds no ready-built copy. -Strict makes a missing optional part (Sound Mixer's media card, an app
# icon) an error instead of a quieter build. Runs on Windows (GitHub Actions' windows-latest).

param([Parameter(Mandatory = $true)][string]$Stage, [Parameter(Mandatory = $true)][string]$Out)
$ErrorActionPreference = 'Stop'
$bad = 0
New-Item -ItemType Directory -Force -Path $Out | Out-Null
$Out = (Resolve-Path $Out).Path
foreach ($dir in Get-ChildItem -LiteralPath $Stage -Directory | Sort-Object Name) {
    $build = Join-Path $dir.FullName 'Build.ps1'
    if (-not (Test-Path -LiteralPath $build)) { continue }
    $exe = if ($dir.Name -eq 'updater') { 'OysterUpdater.exe' } else {
        $cs = @(Get-ChildItem -LiteralPath $dir.FullName -Filter *.cs)
        if ($cs.Count -ne 1) { Write-Host "::error::$($dir.Name) should have one .cs file next to Build.ps1"; $bad++; continue }
        $cs[0].BaseName + '.exe'
    }
    $target = Join-Path (Join-Path $Out $dir.Name) $exe
    try {
        & $build -Out $target -Strict
        $size = (Get-Item -LiteralPath $target).Length
        $hash = (Get-FileHash -LiteralPath $target -Algorithm SHA256).Hash
        Write-Host ("OK  {0,-18} {1,-22} {2,9:N0} bytes  SHA256 {3}" -f $dir.Name, $exe, $size, $hash)
    }
    catch { Write-Host "::error::$($dir.Name): $($_.Exception.Message)"; $bad++ }
}
if ($bad) { exit 1 }
