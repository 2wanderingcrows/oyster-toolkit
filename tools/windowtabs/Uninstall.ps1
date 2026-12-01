# Window Tabs - uninstaller
# Shows every tab as a normal window again, stops Window Tabs, removes it from startup and deletes its
# folder (settings and saved groups included).

$AppName = 'WindowTabs'
$target  = Join-Path $env:LOCALAPPDATA $AppName
$exe     = Join-Path $target "$AppName.exe"
$runKey  = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run'
$parked  = Join-Path $env:LOCALAPPDATA 'WindowsUnlockedToolkit\turned-off\WindowTabs.run.txt'

Write-Host ''
Write-Host 'Window Tabs - uninstall' -ForegroundColor Cyan
Write-Host ''

# Hidden tabs come back first, so no window is ever left out of sight.
if (Test-Path -LiteralPath $exe) {
    Start-Process -FilePath $exe -ArgumentList '--exit' -WindowStyle Hidden -Wait -ErrorAction SilentlyContinue
}
Get-Process -Name $AppName -ErrorAction SilentlyContinue | Stop-Process -Force
Start-Sleep -Milliseconds 300
if (Test-Path -LiteralPath $exe) {
    Start-Process -FilePath $exe -ArgumentList '--rescue' -WindowStyle Hidden -Wait -ErrorAction SilentlyContinue
}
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
