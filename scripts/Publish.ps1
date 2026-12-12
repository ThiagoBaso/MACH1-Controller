param([switch]$SkipBuild)
. "$PSScriptRoot/Environment.ps1"
Push-Location $ProjectRoot
try {
    if (!$SkipBuild) { & "$PSScriptRoot/Build.ps1" }
    Invoke-Dotnet publish src/Mach1.Desktop/Mach1.Desktop.csproj -c Release -r win-x64 --self-contained true '-p:PublishSingleFile=false' '-p:PublishTrimmed=false' -o artifacts/publish/win-x64 --configfile NuGet.Config
    & "$PSScriptRoot/Publish-CpuReader.ps1"
    $publishRoot = [IO.Path]::GetFullPath((Join-Path $ProjectRoot 'artifacts/publish/win-x64')).TrimEnd('\')
    $cpuSetup = [IO.Path]::GetFullPath((Join-Path $publishRoot 'CpuSetup'))
    if (!$cpuSetup.StartsWith($publishRoot + '\', [StringComparison]::OrdinalIgnoreCase)) { throw 'Destino de publicação inválido.' }
    if (Test-Path -LiteralPath $cpuSetup) {
        if (((Get-Item -LiteralPath $cpuSetup).Attributes -band [IO.FileAttributes]::ReparsePoint) -ne 0) { throw 'Destino é um link; publicação cancelada.' }
        Remove-Item -LiteralPath $cpuSetup -Recurse -Force
    }
    New-Item -ItemType Directory -Force (Join-Path $cpuSetup 'scripts'),(Join-Path $cpuSetup 'artifacts') | Out-Null
    Copy-Item -LiteralPath (Join-Path $ProjectRoot 'scripts/Install-CpuReaderTask.ps1'),(Join-Path $ProjectRoot 'scripts/Update-InstalledCpuReader.ps1'),(Join-Path $ProjectRoot 'scripts/Setup-CpuReader.ps1'),(Join-Path $ProjectRoot 'scripts/Configurar leitor da CPU.cmd') -Destination (Join-Path $cpuSetup 'scripts')
    Copy-Item -LiteralPath (Join-Path $ProjectRoot 'artifacts/cpu-reader') -Destination (Join-Path $cpuSetup 'artifacts/cpu-reader') -Recurse -Force
    Copy-Item -LiteralPath (Join-Path $ProjectRoot 'artifacts/cpu-reader-manifest.json') -Destination (Join-Path $cpuSetup 'artifacts')
    Copy-Item -LiteralPath README.md -Destination artifacts/publish/win-x64/README.md
    New-Item -ItemType Directory -Force artifacts/publish/win-x64/docs | Out-Null
    Get-ChildItem -LiteralPath docs -File | ForEach-Object { Copy-Item -LiteralPath $_.FullName -Destination artifacts/publish/win-x64/docs }
    Copy-Item -LiteralPath docs/HARDWARE_VALIDATION_CHECKLIST.md -Destination artifacts/publish/win-x64/HARDWARE_VALIDATION_CHECKLIST.md
    & "$PSScriptRoot/Collect-Licenses.ps1"
    Compress-Archive -Path artifacts/publish/win-x64/* -DestinationPath "artifacts/MACH1-Display-Controller-$ProductVersion-win-x64.zip" -Force
} finally { Pop-Location }
