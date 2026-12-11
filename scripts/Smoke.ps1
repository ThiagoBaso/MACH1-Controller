. "$PSScriptRoot/Environment.ps1"
$executable = Join-Path $ProjectRoot 'src/Mach1.Desktop/bin/Release/net10.0-windows/win-x64/Mach1.Desktop.exe'
if (!(Test-Path -LiteralPath $executable)) { throw 'Build Release first.' }
# --smoke-test never opens HID or hardware sensors and never registers Windows startup.
$smoke = Start-Process -FilePath $executable -ArgumentList '--smoke-test' -PassThru -WindowStyle Hidden
$readyClock = [Diagnostics.Stopwatch]::StartNew()
$activationEvent = $null
while ($readyClock.Elapsed.TotalSeconds -lt 10 -and !$smoke.HasExited) {
    try { $activationEvent = [Threading.EventWaitHandle]::OpenExisting('Local\MACH1DisplayController.Activate.Smoke'); break }
    catch [Threading.WaitHandleCannotBeOpenedException] { Start-Sleep -Milliseconds 30 }
}
if (!$activationEvent) { throw 'Smoke single-instance event missing' }
$activationEvent.Dispose()
$second = Start-Process -FilePath $executable -ArgumentList '--smoke-test' -PassThru -WindowStyle Hidden
if (!$second.WaitForExit(10000)) { $second.Kill(); throw 'Second instance did not exit' }
if ($second.ExitCode -ne 0) { throw "Second instance failed ($($second.ExitCode))" }
if (!$smoke.WaitForExit(20000)) { $smoke.Kill(); throw 'WPF smoke timeout' }
if ($smoke.ExitCode -ne 0) { throw "WPF smoke failed ($($smoke.ExitCode))" }
'WPF smoke passed: tabs, profiles, popup/contrast, fake preview/on/off, missing CPU with independent GPU profile and single instance; no HID or physical sensors.'
