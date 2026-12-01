# Focus Guard - uninstaller
# Stops Focus Guard, removes it from startup and deletes its folder (settings included).

$AppName = 'FocusGuard'
$target  = Join-Path $env:LOCALAPPDATA $AppName
$exe     = Join-Path $target "$AppName.exe"
$runKey  = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run'
$parked  = Join-Path $env:LOCALAPPDATA 'WindowsUnlockedToolkit\turned-off\FocusGuard.run.txt'

Write-Host ''
Write-Host 'Focus Guard - uninstall' -ForegroundColor Cyan
Write-Host ''

if (Test-Path -LiteralPath $exe) { Start-Process -FilePath $exe -ArgumentList '--exit' -WindowStyle Hidden -ErrorAction SilentlyContinue; Start-Sleep -Milliseconds 1500 }
Get-Process -Name $AppName -ErrorAction SilentlyContinue | Stop-Process -Force
Remove-ItemProperty -Path $runKey -Name $AppName -ErrorAction SilentlyContinue
Remove-Item -LiteralPath $parked -Force -ErrorAction SilentlyContinue
Start-Sleep -Milliseconds 300

if (Test-Path -LiteralPath $target) {
    Remove-Item -LiteralPath $target -Recurse -Force -ErrorAction SilentlyContinue
}

if (Test-Path -LiteralPath $target) {
    Write-Host "Mostly removed, but this folder couldn't be deleted: $target" -ForegroundColor Yellow
    Write-Host 'You can delete it by hand.'
}
else {
    Write-Host 'Removed.' -ForegroundColor Green
}
