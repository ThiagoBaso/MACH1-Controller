$ErrorActionPreference = 'Stop'
$ProjectRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
[xml]$VersionProperties = Get-Content -LiteralPath (Join-Path $ProjectRoot 'Directory.Build.props') -Raw
$ProductVersion = [string]$VersionProperties.Project.PropertyGroup.Version
$localDotnet = Join-Path $ProjectRoot '.tools/dotnet/dotnet.exe'
$Dotnet = if (Test-Path -LiteralPath $localDotnet) { $localDotnet } else { (Get-Command dotnet -ErrorAction Stop).Source }
$env:DOTNET_CLI_HOME = Join-Path $ProjectRoot '.tools/cli'
$env:NUGET_PACKAGES = Join-Path $ProjectRoot '.tools/packages'
$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
$env:DOTNET_GENERATE_ASPNET_CERTIFICATE = 'false'
$env:DOTNET_ADD_GLOBAL_TOOLS_TO_PATH = 'false'
$env:DOTNET_NOLOGO = '1'
$env:VSTEST_ARTIFACTS_DIRECTORY = Join-Path $ProjectRoot 'artifacts/test-results'
$env:DOTNET_ROOT = Split-Path -Parent $Dotnet
function Invoke-Dotnet {
    & $Dotnet @args
    if ($LASTEXITCODE -ne 0) { throw "dotnet failed ($LASTEXITCODE)" }
}
