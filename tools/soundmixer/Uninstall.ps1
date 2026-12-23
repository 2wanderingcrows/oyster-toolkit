# Sound Mixer - uninstaller
# Turns the microphone back on, stops Sound Mixer, removes it from startup and deletes its folder (settings and remembered volumes included).
# Apps you sent to another output stay there; set them back to Default in Sound Mixer first, or in
# Settings > System > Sound > Volume mixer.

$AppName = 'SoundMixer'
$target  = Join-Path $env:LOCALAPPDATA $AppName
$exe     = Join-Path $target "$AppName.exe"
$runKey  = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run'
$parked  = Join-Path $env:LOCALAPPDATA 'OysterToolkit\turned-off\SoundMixer.run.txt'

Write-Host ''
Write-Host 'Sound Mixer - uninstall' -ForegroundColor Cyan
Write-Host ''

# Turn the microphone back on first, so removing it never leaves you muted without knowing why.
try {
    $h = $null
    if ([System.Threading.EventWaitHandle]::TryOpenExisting('Local\SoundMixer_MicUnmute', [ref]$h)) { $h.Set() | Out-Null; $h.Dispose(); Start-Sleep -Milliseconds 400 }
} catch { }
if (Test-Path -LiteralPath $exe) { Start-Process -FilePath $exe -ArgumentList '--exit' -WindowStyle Hidden -ErrorAction SilentlyContinue; Start-Sleep -Milliseconds 900 }
Get-Process -Name $AppName -ErrorAction SilentlyContinue | Stop-Process -Force
# Web apps given their own slider: point their shortcuts back at the browser before their folder goes.
if ((Test-Path -LiteralPath $exe) -and (Test-Path -LiteralPath (Join-Path $target 'WebApps'))) {
    Start-Process -FilePath $exe -ArgumentList '--web-apps-back' -WindowStyle Hidden -Wait -ErrorAction SilentlyContinue
}
Remove-ItemProperty -Path $runKey -Name $AppName -ErrorAction SilentlyContinue
Remove-Item -LiteralPath (Join-Path ([Environment]::GetFolderPath('Programs')) 'Sound Mixer.lnk') -Force -ErrorAction SilentlyContinue

# If Sound Mixer took the place of Windows' volume icon, give it back.
$marker = Join-Path $target 'replaced-windows-icon.txt'
if (Test-Path -LiteralPath $marker) {
    $before = ''
    try { $before = ([System.IO.File]::ReadAllText($marker)).Trim() } catch { }
    $policy = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Policies\Explorer'
    $what = 'delete'
    if ($before -match '^\d+$') { $what = $before }
    if ($before -ne '1') {
        # Windows lets only administrators change this setting, so Sound Mixer's own helper does it after the usual prompt.
        $sid = [System.Security.Principal.WindowsIdentity]::GetCurrent().User.Value
        try { Start-Process -FilePath $exe -ArgumentList '--policy', $sid, $what -Verb RunAs -WindowStyle Hidden -Wait -ErrorAction Stop }
        catch { Write-Host "Windows' volume icon couldn't be brought back automatically. Remove HideSCAVolume from $policy as an administrator." -ForegroundColor Yellow }
    }
    if ($before -ne '1') {
        Write-Host 'Bringing back the Windows volume icon (the taskbar restarts for a moment)...'
        Get-Process -Name explorer -ErrorAction SilentlyContinue | Stop-Process -Force
        Start-Sleep -Seconds 2
        if (-not (Get-Process -Name explorer -ErrorAction SilentlyContinue)) { Start-Process -FilePath (Join-Path $env:WINDIR 'explorer.exe') }
    }
}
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
