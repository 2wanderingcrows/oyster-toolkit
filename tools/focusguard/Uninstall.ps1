# Focus Guard - uninstaller
# Stops Focus Guard, removes it from startup and deletes its folder (settings included).

$AppName = 'FocusGuard'
$target  = Join-Path $env:LOCALAPPDATA $AppName
$exe     = Join-Path $target "$AppName.exe"
$runKey  = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run'
$parked  = Join-Path $env:LOCALAPPDATA 'OysterToolkit\turned-off\FocusGuard.run.txt'

Write-Host ''
Write-Host 'Focus Guard - uninstall' -ForegroundColor Cyan
Write-Host ''

# A locked focus session can't be ended early, and that includes removing Focus Guard.
$session = Join-Path $target 'session.ini'
if (Test-Path -LiteralPath $session) {
    $line = Get-Content -LiteralPath $session -ErrorAction SilentlyContinue | Where-Object { $_ -like 'LockedUntil=*' } | Select-Object -First 1
    if ($line) {
        $until = [DateTime]::MinValue
        $ok = [DateTime]::TryParseExact($line.Substring(12), 'yyyy-MM-ddTHH:mm:ss.fffZ', [Globalization.CultureInfo]::InvariantCulture,
            ([Globalization.DateTimeStyles]::AssumeUniversal -bor [Globalization.DateTimeStyles]::AdjustToUniversal), [ref]$until)
        if ($ok -and $until -gt [DateTime]::UtcNow -and $until -lt [DateTime]::UtcNow.AddHours(12)) {
            Write-Host ('A locked focus session is running until ' + $until.ToLocalTime().ToString('t') + '. Focus Guard can be removed after that.') -ForegroundColor Yellow
            exit 1
        }
    }
}

if (Test-Path -LiteralPath $exe) { Start-Process -FilePath $exe -ArgumentList '--exit' -WindowStyle Hidden -ErrorAction SilentlyContinue; Start-Sleep -Milliseconds 1500 }
Get-Process -Name $AppName -ErrorAction SilentlyContinue | Stop-Process -Force
# Windows' proxy settings go back as they were, in case Focus Guard was ended before it could do that itself.
if (Test-Path -LiteralPath $exe) { Start-Process -FilePath $exe -ArgumentList '--netoff' -WindowStyle Hidden -Wait -ErrorAction SilentlyContinue }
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
