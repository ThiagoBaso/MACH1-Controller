. "$PSScriptRoot/Environment.ps1"
foreach ($entry in Import-Csv -LiteralPath (Join-Path $ProjectRoot 'docs/REFERENCE_INVENTORY.csv')) {
    $path = Join-Path $ProjectRoot $entry.Path
    if (!(Test-Path -LiteralPath $path)) { throw "Missing reference: $($entry.Path)" }
    if ((Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash -ne $entry.SHA256) { throw "Reference changed: $($entry.Path)" }
}
'All 16 original reference files retain their inventoried SHA-256 hashes.'
