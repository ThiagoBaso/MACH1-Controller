param([switch]$SkipBuild)
. "$PSScriptRoot/Environment.ps1"
Push-Location $ProjectRoot
try {
    if (!$SkipBuild) { & "$PSScriptRoot/Build.ps1" }
    Invoke-Dotnet publish src/Mach1.Desktop/Mach1.Desktop.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=false -p:PublishTrimmed=false -o artifacts/publish/win-x64 --configfile NuGet.Config
    Copy-Item -LiteralPath README.md -Destination artifacts/publish/win-x64/README.md
    New-Item -ItemType Directory -Force artifacts/publish/win-x64/docs | Out-Null
    Get-ChildItem -LiteralPath docs -File | ForEach-Object { Copy-Item -LiteralPath $_.FullName -Destination artifacts/publish/win-x64/docs }
    Copy-Item -LiteralPath docs/HARDWARE_VALIDATION_CHECKLIST.md -Destination artifacts/publish/win-x64/HARDWARE_VALIDATION_CHECKLIST.md
    & "$PSScriptRoot/Collect-Licenses.ps1"
    Compress-Archive -Path artifacts/publish/win-x64/* -DestinationPath "artifacts/MACH1-Display-Controller-$ProductVersion-win-x64.zip" -Force
} finally { Pop-Location }
