param([switch]$SkipRestore)
. "$PSScriptRoot/Environment.ps1"
Push-Location $ProjectRoot
try {
    if (!$SkipRestore) { Invoke-Dotnet restore Mach1DisplayController.sln --configfile NuGet.Config --locked-mode }
    Invoke-Dotnet build Mach1DisplayController.sln -c Release --no-restore
    Invoke-Dotnet test tests/Mach1.Tests/Mach1.Tests.csproj -c Release --no-build --no-restore --logger 'trx;LogFileName=offline.trx' --results-directory artifacts/test-results
} finally { Pop-Location }
