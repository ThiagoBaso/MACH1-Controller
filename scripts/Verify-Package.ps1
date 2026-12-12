. "$PSScriptRoot/Environment.ps1"
$msiPath = Join-Path $ProjectRoot "artifacts/MACH1-Display-Controller-$ProductVersion-win-x64.msi"
# OpenDatabase mode 0 is read-only. No InstallProduct, ConfigureProduct or action execution.
$installer = New-Object -ComObject WindowsInstaller.Installer
$database = $installer.OpenDatabase($msiPath, 0)
$properties = @{}
$view = $database.OpenView('SELECT `Property`, `Value` FROM `Property`')
$view.Execute()
while ($record = $view.Fetch()) { $properties[$record.StringData(1)] = $record.StringData(2) }
$view.Close()
if ($properties['ProductVersion'] -ne $ProductVersion) { throw 'Unexpected MSI version.' }
if ($properties['ALLUSERS']) { throw 'MSI must be per-user.' }
$view = $database.OpenView('SELECT `Action`, `Type`, `Target` FROM `CustomAction`')
$view.Execute()
$actions = @()
while ($record = $view.Fetch()) { $actions += [pscustomobject]@{ Action=$record.StringData(1); Type=$record.IntegerData(2); Target=$record.StringData(3) } }
$view.Close()
if ($actions.Count -ne 1 -or $actions[0].Action -ne 'RemoveUserStartup' -or $actions[0].Type -ne 1042 -or $actions[0].Target -ne '--uninstall-cleanup') { throw 'Unexpected custom action.' }
$view = $database.OpenView('SELECT `Condition` FROM `InstallExecuteSequence` WHERE `Action` = ''RemoveUserStartup''')
$view.Execute(); $record = $view.Fetch()
if (!$record -or $record.StringData(1) -ne 'REMOVE~="ALL" AND NOT UPGRADINGPRODUCTCODE') { throw 'Cleanup must run only at uninstall.' }
$view.Close()
Add-Type -AssemblyName System.IO.Compression.FileSystem
$zip = [IO.Compression.ZipFile]::OpenRead((Join-Path $ProjectRoot "artifacts/MACH1-Display-Controller-$ProductVersion-win-x64.zip"))
try {
    $names = @($zip.Entries | ForEach-Object { $_.FullName.Replace('\','/') })
    foreach ($required in @('Mach1.Desktop.exe','coreclr.dll','hostfxr.dll','licenses/packages.csv','docs/HARDWARE_VALIDATION_CHECKLIST.md','docs/VALIDATION_RESULTS.md','CpuSetup/scripts/Setup-CpuReader.ps1','CpuSetup/scripts/Update-InstalledCpuReader.ps1','CpuSetup/artifacts/cpu-reader/Mach1.CpuReader.exe')) {
        if ($names -notcontains $required) { throw "Missing publish file: $required" }
    }
    if ($names | Where-Object { $_ -match '(?i)(^|/)(DeviceDriver\.exe|nvml\.dll|FirmwareUpdateTool[^/]*|smoke-data|reference)(/|$)' -or $_ -match '(?i)\.py$' }) { throw 'Prohibited or development-only publish content.' }
} finally { $zip.Dispose() }
"Package verified read-only: per-user $ProductVersion, uninstall-only cleanup, self-contained payload and required docs; no vendor tools or smoke data."
