. "$PSScriptRoot/Environment.ps1"
Push-Location $ProjectRoot
try {
    Invoke-Dotnet publish src/Mach1.CpuReader/Mach1.CpuReader.csproj -c Release -r win-x64 --self-contained true '-p:PublishSingleFile=false' '-p:PublishTrimmed=false' -o artifacts/cpu-reader --configfile NuGet.Config
    $source = Join-Path $ProjectRoot 'artifacts/cpu-reader'
    if (!(Test-Path -LiteralPath (Join-Path $source 'Mach1.CpuReader.exe'))) { throw 'Leitor não publicado.' }
    New-Item -ItemType Directory -Force (Join-Path $source 'licenses') | Out-Null
    Copy-Item -LiteralPath (Join-Path $ProjectRoot 'THIRD_PARTY_NOTICES.md') -Destination $source
    Get-ChildItem -LiteralPath (Join-Path $ProjectRoot 'licenses') -File | ForEach-Object { Copy-Item -LiteralPath $_.FullName -Destination (Join-Path $source 'licenses') }
    $dotnetPath = Split-Path -Parent $Dotnet
    foreach ($notice in @('LICENSE.txt','ThirdPartyNotices.txt')) { Copy-Item -LiteralPath (Join-Path $dotnetPath $notice) -Destination (Join-Path $source "licenses/dotnet-$notice") }
    if (Get-ChildItem -LiteralPath $source -Directory -Recurse | Where-Object { ($_.Attributes -band [IO.FileAttributes]::ReparsePoint) -ne 0 }) { throw 'Links não são permitidos no pacote.' }
    $files = Get-ChildItem -LiteralPath $source -File -Recurse | Sort-Object FullName
    if ($files | Where-Object { ($_.Attributes -band [IO.FileAttributes]::ReparsePoint) -ne 0 }) { throw 'Links não são permitidos no pacote.' }
    $manifest = foreach ($file in $files) {
        [pscustomobject]@{Path=$file.FullName.Substring($source.Length + 1); SHA256=(Get-FileHash -LiteralPath $file.FullName -Algorithm SHA256).Hash}
    }
    $manifest | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $ProjectRoot 'artifacts/cpu-reader-manifest.json') -Encoding utf8
} finally { Pop-Location }
