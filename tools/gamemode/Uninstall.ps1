# Game Mode - uninstaller
# Wakes anything a mode paused, stops Game Mode, removes it from startup and deletes its folder
# (settings and modes included). Desktop shortcuts it made are removed too.

$AppName = 'GameMode'
$target  = Join-Path $env:LOCALAPPDATA $AppName
$exe     = Join-Path $target "$AppName.exe"
$runKey  = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run'
$parked  = Join-Path $env:LOCALAPPDATA 'WindowsUnlockedToolkit\turned-off\GameMode.run.txt'

Write-Host ''
Write-Host 'Game Mode - uninstall' -ForegroundColor Cyan
Write-Host ''

# --recover turns the mode off (if one is on) and wakes everything first.
if (Test-Path -LiteralPath $exe) { Start-Process -FilePath $exe -ArgumentList '--recover' -WindowStyle Hidden -Wait -ErrorAction SilentlyContinue }
Get-Process -Name $AppName -ErrorAction SilentlyContinue | Stop-Process -Force
Remove-ItemProperty -Path $runKey -Name $AppName -ErrorAction SilentlyContinue
Remove-Item -LiteralPath $parked -Force -ErrorAction SilentlyContinue
Start-Sleep -Milliseconds 300

# Shortcuts made with "Save shortcut to desktop" point at the program being removed.
$desktop = [Environment]::GetFolderPath('Desktop')
Get-ChildItem -LiteralPath $desktop -Filter '* (Game Mode).lnk' -ErrorAction SilentlyContinue | Remove-Item -Force -ErrorAction SilentlyContinue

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
