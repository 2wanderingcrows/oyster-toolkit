param([string]$Exe, [string]$Browser, [string]$Tag)
$b = if ($Browser -eq 'edge') { "${env:ProgramFiles(x86)}\Microsoft\Edge\Application\msedge.exe" } else { "$env:ProgramFiles\Google\Chrome\Application\chrome.exe" }
$env:SHOW = '1'
$t = [Reflection.Assembly]::LoadFrom($Exe).GetType('SoundMixer.LinkCatcher')
$m = $t.GetMethod('OriginalCheck', [Reflection.BindingFlags]'Static,NonPublic,Public')
$dir = Join-Path $env:RUNNER_TEMP 'smdir'; New-Item -ItemType Directory -Force $dir | Out-Null
$t.Assembly.GetType('SoundMixer.Program').GetField('Dir', [Reflection.BindingFlags]'Static,Public').SetValue($null, $dir)
$bad = 0; $n = 0; $sw = [Diagnostics.Stopwatch]::StartNew()
while ($n -lt 15 -and $sw.Elapsed.TotalMinutes -lt 9) { $n++; $r = $m.Invoke($null, @($b)); if ($r -ne 'ok') { $bad++ }; Write-Host "RESULT $Tag $Browser run $n at $([int]$sw.Elapsed.TotalSeconds) s: $r" }
Write-Host "SUMMARY $Tag $Browser failed $bad of $n"
