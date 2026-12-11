param([Parameter(Mandatory=$true)][string]$SourceDirectory,
      [Parameter(Mandatory=$true)][string]$ManifestFile,
      [Parameter(Mandatory=$true)][string]$ResultFile)
$ErrorActionPreference = 'Stop'
$taskName = 'MACH1DisplayControllerCpuReaderV2'
$installRoot = Join-Path ([Environment]::GetFolderPath('ProgramFiles')) 'MACH1DisplayControllerCpuV2'
$target = Join-Path $installRoot 'CpuReader'
$registered = $null
try {
    $identity = [Security.Principal.WindowsIdentity]::GetCurrent()
    if (!(New-Object Security.Principal.WindowsPrincipal($identity)).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) { throw 'A instalação exige confirmação UAC.' }
    $sid = $identity.User.Value
    $source = [IO.Path]::GetFullPath($SourceDirectory).TrimEnd('\')
    $manifestPath = [IO.Path]::GetFullPath($ManifestFile)
    $expectedRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
    if (!$source.StartsWith($expectedRoot + '\', [StringComparison]::OrdinalIgnoreCase) -or !$manifestPath.StartsWith($expectedRoot + '\', [StringComparison]::OrdinalIgnoreCase)) { throw 'Origem deve estar neste projeto.' }
    if (Test-Path -LiteralPath $installRoot) { throw 'Pasta de instalação já existe. Não será substituída automaticamente.' }
    $scheduler = New-Object -ComObject Schedule.Service
    $scheduler.Connect()
    $folder = $scheduler.GetFolder('\')
    try { $existing = $folder.GetTask($taskName) } catch { $existing = $null }
    if ($null -ne $existing) { throw 'Uma tarefa com este nome já existe. Não será substituída.' }
    $manifest = Get-Content -LiteralPath $manifestPath -Raw | ConvertFrom-Json
    if ($manifest.Count -eq 0 -or !($manifest | Where-Object { $_.Path -eq 'Mach1.CpuReader.exe' })) { throw 'Manifesto incompleto.' }
    foreach ($entry in $manifest) {
        $resolved = [IO.Path]::GetFullPath((Join-Path $source $entry.Path))
        if (!$resolved.StartsWith($source + '\', [StringComparison]::OrdinalIgnoreCase)) { throw 'Caminho fora do pacote.' }
        $item = Get-Item -LiteralPath $resolved
        if (($item.Attributes -band [IO.FileAttributes]::ReparsePoint) -ne 0 -or (Get-FileHash -LiteralPath $resolved -Algorithm SHA256).Hash -ne $entry.SHA256) { throw 'Arquivo divergente ou link no pacote.' }
    }
    New-Item -ItemType Directory -Path $installRoot | Out-Null
    if (((Get-Item -LiteralPath $installRoot).Attributes -band [IO.FileAttributes]::ReparsePoint) -ne 0) { throw 'Diretório de instalação é um link.' }
    & icacls.exe $installRoot /inheritance:r /grant:r '*S-1-5-18:(OI)(CI)F' '*S-1-5-32-544:(OI)(CI)F' '*S-1-5-32-545:(OI)(CI)RX' | Out-Null
    if ($LASTEXITCODE -ne 0) { throw 'Não foi possível proteger o diretório de instalação.' }
    & icacls.exe $installRoot /setowner '*S-1-5-32-544' | Out-Null
    if ($LASTEXITCODE -ne 0) { throw 'Não foi possível definir o proprietário administrativo.' }
    New-Item -ItemType Directory -Path $target | Out-Null
    foreach ($entry in $manifest) {
        $from = [IO.Path]::GetFullPath((Join-Path $source $entry.Path))
        $to = [IO.Path]::GetFullPath((Join-Path $target $entry.Path))
        if (!$to.StartsWith($target + '\', [StringComparison]::OrdinalIgnoreCase)) { throw 'Destino fora da pasta protegida.' }
        $parent = Split-Path -Parent $to
        if (!(Test-Path -LiteralPath $parent)) { New-Item -ItemType Directory -Path $parent -Force | Out-Null }
        Copy-Item -LiteralPath $from -Destination $to
        if ((Get-FileHash -LiteralPath $to -Algorithm SHA256).Hash -ne $entry.SHA256) { throw 'Falha ao verificar cópia.' }
    }
    & icacls.exe $installRoot /setowner '*S-1-5-32-544' /T /C | Out-Null
    if ($LASTEXITCODE -ne 0) { throw 'Não foi possível definir os proprietários dos arquivos.' }
    $definition = $scheduler.NewTask(0)
    $definition.RegistrationInfo.Description = 'Leitor de temperatura e potência da CPU para MACH1 Display Controller; somente leitura, sem HID.'
    $definition.Principal.UserId = $sid
    $definition.Principal.LogonType = 3 # interactive token; no stored password
    $definition.Principal.RunLevel = 1 # highest, for PawnIO
    $definition.Settings.Enabled = $true
    $definition.Settings.AllowDemandStart = $true
    $definition.Settings.DisallowStartIfOnBatteries = $false
    $definition.Settings.StopIfGoingOnBatteries = $false
    $definition.Settings.MultipleInstances = 2 # ignore new
    $definition.Settings.ExecutionTimeLimit = 'PT0S'
    $action = $definition.Actions.Create(0)
    $action.Path = Join-Path $target 'Mach1.CpuReader.exe'
    $action.WorkingDirectory = $target
    # Owners: Administrators. Standard user can read/run, but cannot modify the task.
    $security = 'O:BAG:BAD:P(A;;FA;;;SY)(A;;FA;;;BA)(A;;FRFX;;;' + $sid + ')'
    $registered = $folder.RegisterTaskDefinition($taskName, $definition, 2, $sid, $null, 3, $security)
    $sddl = $registered.GetSecurityDescriptor(7)
    $descriptor = New-Object Security.AccessControl.RawSecurityDescriptor($sddl)
    if ($descriptor.Owner.Value -notin @('S-1-5-32-544','S-1-5-18') -or $null -eq $descriptor.DiscretionaryAcl) { throw 'Proprietário ou ACL da tarefa não são seguros.' }
    foreach ($ace in $descriptor.DiscretionaryAcl) {
        if ($ace -isnot [Security.AccessControl.QualifiedAce]) { throw 'Regra de segurança desconhecida.' }
        if ($ace.AceQualifier -eq [Security.AccessControl.AceQualifier]::AccessAllowed -and $ace.SecurityIdentifier.Value -notin @('S-1-5-32-544','S-1-5-18') -and ($ace.AccessMask -band 0x500D0156) -ne 0) { throw 'Usuário sem elevação poderia alterar a tarefa.' }
    }
    [pscustomobject]@{Success=$true; Task=$taskName; Location=$target; UserSid=$sid; Trigger='on-demand'; Action=$action.Path} | ConvertTo-Json | Set-Content -LiteralPath $ResultFile -Encoding utf8
} catch {
    if ($null -ne $registered) { try { $folder.DeleteTask($taskName, 0) } catch { } }
    [pscustomobject]@{Success=$false; Error=$_.Exception.Message} | ConvertTo-Json | Set-Content -LiteralPath $ResultFile -Encoding utf8
    exit 1
} finally { if ($identity) { $identity.Dispose() } }
