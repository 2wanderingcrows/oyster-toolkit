# Startup Minimizer - uninstaller
# Switches back on any startup apps it was opening later, removes it from startup, and deletes its
# folder (settings included).

$AppName = 'StartupMinimizer'
$target  = Join-Path $env:LOCALAPPDATA $AppName
$exe     = Join-Path $target "$AppName.exe"
$runKey  = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run'
$parked  = Join-Path $env:LOCALAPPDATA 'WindowsUnlockedToolkit\turned-off\StartupMinimizer.run.txt'

Write-Host ''
Write-Host 'Startup Minimizer - uninstall' -ForegroundColor Cyan
Write-Host ''

Get-Process -Name $AppName -ErrorAction SilentlyContinue | Stop-Process -Force
if (Test-Path -LiteralPath $exe) {
    $p = Start-Process -FilePath $exe -ArgumentList '--restore' -PassThru -WindowStyle Hidden
    $p.WaitForExit(15000) | Out-Null
}
Remove-ItemProperty -Path $runKey -Name $AppName -ErrorAction SilentlyContinue
Remove-Item -LiteralPath $parked -Force -ErrorAction SilentlyContinue
$oldLnk = Join-Path ([Environment]::GetFolderPath('Startup')) 'Minimize Startup Apps.lnk'
Remove-Item -LiteralPath $oldLnk -Force -ErrorAction SilentlyContinue
Start-Sleep -Milliseconds 300

if (Test-Path -LiteralPath $target) {
    Remove-Item -LiteralPath $target -Recurse -Force -ErrorAction SilentlyContinue
}

if (Test-Path -LiteralPath $target) {
    Write-Host "Mostly removed, but this folder couldn't be deleted: $target" -ForegroundColor Yellow
    Write-Host 'You can delete it by hand.'
}
else {
    Write-Host 'Removed. Apps it was opening later are back in your normal startup list.' -ForegroundColor Green
}
