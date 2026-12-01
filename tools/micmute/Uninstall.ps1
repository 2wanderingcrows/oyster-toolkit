# Mic Mute - uninstaller
# Unmutes your microphone, stops Mic Mute, removes it from startup and deletes its folder (settings included).

$AppName = 'MicMute'
$target  = Join-Path $env:LOCALAPPDATA $AppName
$exe     = Join-Path $target "$AppName.exe"
$runKey  = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run'
$parked  = Join-Path $env:LOCALAPPDATA 'WindowsUnlockedToolkit\turned-off\MicMute.run.txt'

Write-Host ''
Write-Host 'Mic Mute - uninstall' -ForegroundColor Cyan
Write-Host ''

# Unmute first, so removing it never leaves you muted without knowing why.
try {
    $h = $null
    if ([System.Threading.EventWaitHandle]::TryOpenExisting('Local\MicMute_Unmute', [ref]$h)) { $h.Set() | Out-Null; $h.Dispose(); Start-Sleep -Milliseconds 400 }
} catch { }
if (Test-Path -LiteralPath $exe) { Start-Process -FilePath $exe -ArgumentList '--exit' -WindowStyle Hidden -ErrorAction SilentlyContinue; Start-Sleep -Milliseconds 800 }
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
