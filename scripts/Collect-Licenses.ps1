. "$PSScriptRoot/Environment.ps1"
$publishPath = Join-Path $ProjectRoot 'artifacts/publish/win-x64'
$licensePath = Join-Path $publishPath 'licenses'
New-Item -ItemType Directory -Force $licensePath | Out-Null
$assets = Get-Content -LiteralPath (Join-Path $ProjectRoot 'src/Mach1.Desktop/obj/project.assets.json') -Raw | ConvertFrom-Json
$summary = @()
foreach ($library in $assets.libraries.PSObject.Properties) {
    if ($library.Value.type -ne 'package') { continue }
    $packagePath = Join-Path $env:NUGET_PACKAGES $library.Value.path
    $nuspec = Get-ChildItem -LiteralPath $packagePath -Filter '*.nuspec' | Select-Object -First 1
    if (!$nuspec) { throw "Missing nuspec for $($library.Name)" }
    [xml]$spec = Get-Content -LiteralPath $nuspec.FullName -Raw
    $meta = $spec.package.metadata
    $destination = Join-Path $licensePath ($library.Name.Replace('/','-'))
    New-Item -ItemType Directory -Force $destination | Out-Null
    Copy-Item -LiteralPath $nuspec.FullName -Destination $destination
    Get-ChildItem -LiteralPath $packagePath -Recurse -File | Where-Object { $_.Name -match '(?i)license|copying|notice' } | ForEach-Object {
        $relative = $_.FullName.Substring($packagePath.Length + 1).Replace('\','_').Replace('/','_')
        Copy-Item -LiteralPath $_.FullName -Destination (Join-Path $destination $relative)
    }
    $summary += [pscustomobject]@{Package=$library.Name;License=$meta.license.InnerText;LicenseType=$meta.license.type;Source=$meta.projectUrl}
}
$summary | Export-Csv -LiteralPath (Join-Path $licensePath 'packages.csv') -NoTypeInformation -Encoding utf8
Get-ChildItem -LiteralPath (Join-Path $ProjectRoot 'licenses') -File | ForEach-Object { Copy-Item -LiteralPath $_.FullName -Destination $licensePath }
$sdkDirectory = Split-Path -Parent $Dotnet
foreach ($noticeName in @('LICENSE.txt', 'ThirdPartyNotices.txt')) {
    $notice = Join-Path $sdkDirectory $noticeName
    if (Test-Path -LiteralPath $notice) { Copy-Item -LiteralPath $notice -Destination (Join-Path $licensePath ("dotnet-" + $noticeName)) }
    else { throw "Microsoft runtime notice missing: $noticeName. Copy the official runtime license before redistribution." }
}
Copy-Item -LiteralPath (Join-Path $ProjectRoot 'docs/DEPENDENCIES.md') -Destination $licensePath
Copy-Item -LiteralPath (Join-Path $ProjectRoot 'THIRD_PARTY_NOTICES.md') -Destination $publishPath
Write-Output "Collected licenses for $($summary.Count) package(s)."
