param([switch]$SkipPublish)
. "$PSScriptRoot/Environment.ps1"
Push-Location $ProjectRoot
try {
    if (!$SkipPublish) { & "$PSScriptRoot/Publish.ps1" }
    $wix = Join-Path $ProjectRoot '.tools/wix/wix.exe'
    if (!(Test-Path -LiteralPath $wix)) {
        Invoke-Dotnet tool install wix --version 6.0.2 --tool-path .tools/wix --configfile NuGet.Config --allow-roll-forward
    }
    $publishPath = Join-Path $ProjectRoot 'artifacts/publish/win-x64'
    if (!(Test-Path -LiteralPath (Join-Path $publishPath 'Mach1.Desktop.exe'))) { throw 'Publish output missing.' }
    $xml = New-Object System.Xml.XmlDocument
    $xml.LoadXml('<Wix xmlns="http://wixtoolset.org/schemas/v4/wxs"><Package Name="MACH1 Display Controller" Manufacturer="MACH1 Display Controller" Version="1.0.0" UpgradeCode="4525AE40-4690-45B4-8743-A0F68264D923" Scope="perUser" Language="1046"><MajorUpgrade DowngradeErrorMessage="Uma versao mais recente ja esta instalada." /><MediaTemplate EmbedCab="yes" /><StandardDirectory Id="LocalAppDataFolder"><Directory Id="INSTALLFOLDER" Name="Programs"><Directory Id="APPFOLDER" Name="MACH1 Display Controller" /></Directory></StandardDirectory><StandardDirectory Id="ProgramMenuFolder"><Directory Id="MenuFolder" Name="MACH1 Display Controller" /></StandardDirectory><Feature Id="ProductFeature" Title="MACH1 Display Controller" Level="1" /></Package></Wix>')
    $ns = New-Object System.Xml.XmlNamespaceManager $xml.NameTable
    $ns.AddNamespace('w', 'http://wixtoolset.org/schemas/v4/wxs')
    $package = $xml.SelectSingleNode('//w:Package', $ns)
    $package.SetAttribute('Version', $ProductVersion)
    $feature = $xml.SelectSingleNode('//w:Feature', $ns)
    $root = $xml.SelectSingleNode('//w:Directory[@Id="APPFOLDER"]', $ns)
    $directories = @{ '' = $root }
    function Add-WixNode($parent, [string]$name, [hashtable]$attributes) {
        $node = $xml.CreateElement($name, 'http://wixtoolset.org/schemas/v4/wxs')
        foreach ($key in $attributes.Keys) { $node.SetAttribute($key, [string]$attributes[$key]) }
        [void]$parent.AppendChild($node)
        return $node
    }
    $counter = 0
    $executableFileId = $null
    $removedDirectories = @{}
    $hasher = [Security.Cryptography.SHA256]::Create()
    foreach ($file in Get-ChildItem -LiteralPath $publishPath -File -Recurse | Sort-Object FullName) {
        $relative = $file.FullName.Substring($publishPath.Length + 1)
        $parts = $relative.Split([IO.Path]::DirectorySeparatorChar)
        $parent = $root; $directoryKey = ''
        for ($i = 0; $i -lt $parts.Length - 1; $i++) {
            $directoryKey += '/' + $parts[$i]
            if (!$directories.ContainsKey($directoryKey)) {
                $directories[$directoryKey] = Add-WixNode $parent 'Directory' @{ Id = 'Dir' + $directories.Count; Name = $parts[$i] }
            }
            $parent = $directories[$directoryKey]
        }
        $counter++
        $hash = [BitConverter]::ToString($hasher.ComputeHash([Text.Encoding]::UTF8.GetBytes($relative.ToLowerInvariant()))).Replace('-','').Substring(0,32)
        $componentId = "C$hash"
        $fileId = "F$hash"
        $componentGuid = [Guid]::ParseExact($hash, 'N').ToString('B')
        $component = Add-WixNode $parent 'Component' @{ Id=$componentId; Guid=$componentGuid }
        [void](Add-WixNode $component 'File' @{ Id=$fileId; Source=$file.FullName })
        [void](Add-WixNode $component 'RegistryValue' @{ Root='HKCU'; Key='Software\MACH1DisplayController\Files'; Name=$hash; Type='integer'; Value='1'; KeyPath='yes' })
        if (!$removedDirectories.ContainsKey($directoryKey)) {
            [void](Add-WixNode $component 'RemoveFolder' @{ Id="R$hash"; On='uninstall' })
            $removedDirectories[$directoryKey] = $true
        }
        if ($relative -eq 'Mach1.Desktop.exe') { $executableFileId = $fileId }
        [void](Add-WixNode $feature 'ComponentRef' @{ Id=$componentId })
    }
    $hasher.Dispose()
    $menu = $xml.SelectSingleNode('//w:Directory[@Id="MenuFolder"]', $ns)
    $shortcut = Add-WixNode $menu 'Component' @{ Id='MenuShortcut'; Guid='*' }
    [void](Add-WixNode $shortcut 'Shortcut' @{ Id='LaunchShortcut'; Name='MACH1 Display Controller'; Target='[APPFOLDER]Mach1.Desktop.exe'; WorkingDirectory='APPFOLDER' })
    [void](Add-WixNode $shortcut 'RemoveFolder' @{ Id='RemoveMenuFolder'; On='uninstall' })
    [void](Add-WixNode $shortcut 'RegistryValue' @{ Root='HKCU'; Key='Software\MACH1DisplayController'; Name='Installed'; Type='integer'; Value='1'; KeyPath='yes' })
    [void](Add-WixNode $feature 'ComponentRef' @{ Id='MenuShortcut' })
    # The application's narrow cleanup entry point removes ONLY its HKCU Run value.
    # It returns before mutex, sensors, main view model or HID can initialize.
    [void](Add-WixNode $package 'CustomAction' @{ Id='RemoveUserStartup'; FileRef=$executableFileId; ExeCommand='--uninstall-cleanup'; Execute='deferred'; Impersonate='yes'; Return='check' })
    $sequence = Add-WixNode $package 'InstallExecuteSequence' @{}
    [void](Add-WixNode $sequence 'Custom' @{ Action='RemoveUserStartup'; Before='RemoveFiles'; Condition='REMOVE~="ALL" AND NOT UPGRADINGPRODUCTCODE' })
    $xml.Save((Join-Path $ProjectRoot 'artifacts/installer.wxs'))
    & $wix build artifacts/installer.wxs -arch x64 -o "artifacts/MACH1-Display-Controller-$ProductVersion-win-x64.msi" *> artifacts/installer-build.log
    Get-Content -LiteralPath artifacts/installer-build.log -Tail 30
    if ($LASTEXITCODE -ne 0) { throw "WiX failed ($LASTEXITCODE)" }
    Get-FileHash -LiteralPath "artifacts/MACH1-Display-Controller-$ProductVersion-win-x64.msi" -Algorithm SHA256
    Get-ChildItem -LiteralPath artifacts -File | Where-Object { $_.Extension -in '.msi','.zip' } | Sort-Object Name | ForEach-Object {
        (Get-FileHash -LiteralPath $_.FullName -Algorithm SHA256).Hash.ToLowerInvariant() + '  ' + $_.Name
    } | Set-Content -LiteralPath artifacts/SHA256SUMS.txt -Encoding ascii
} finally { Pop-Location }
