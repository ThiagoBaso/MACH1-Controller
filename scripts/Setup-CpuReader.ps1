$ErrorActionPreference = 'Stop'
$packageRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$installedReader = Join-Path ([Environment]::GetFolderPath('ProgramFiles')) 'MACH1DisplayControllerCpuV2\CpuReader'
$scriptName = if (Test-Path -LiteralPath $installedReader) { 'Update-InstalledCpuReader.ps1' } else { 'Install-CpuReaderTask.ps1' }
$installer = Join-Path $PSScriptRoot $scriptName
$source = Join-Path $packageRoot 'artifacts/cpu-reader'
$manifest = Join-Path $packageRoot 'artifacts/cpu-reader-manifest.json'
$resultDirectory = Join-Path ([Environment]::GetFolderPath('LocalApplicationData')) 'MACH1DisplayController'
New-Item -ItemType Directory -Force -Path $resultDirectory | Out-Null
$result = Join-Path $resultDirectory ('cpu-task-install-' + [Guid]::NewGuid().ToString('N') + '.json')
$arguments = '-NoProfile -ExecutionPolicy Bypass -File "' + $installer + '" -SourceDirectory "' + $source + '" -ManifestFile "' + $manifest + '" -ResultFile "' + $result + '"'
try {
    $process = Start-Process -FilePath "$env:SystemRoot\System32\WindowsPowerShell\v1.0\powershell.exe" -ArgumentList $arguments -Verb RunAs -PassThru -WindowStyle Hidden
    $process.WaitForExit()
    if (Test-Path -LiteralPath $result) { Get-Content -LiteralPath $result -Raw }
    if ($process.ExitCode -ne 0) { throw "Configuração não concluída. Resultado: $result" }
    'Leitor de CPU configurado. Reinicie o MACH1 Display Controller.'
} catch [System.ComponentModel.Win32Exception] {
    if ($_.Exception.NativeErrorCode -eq 1223) { throw 'A confirmação UAC foi cancelada; a configuração não foi alterada.' }
    throw
}
