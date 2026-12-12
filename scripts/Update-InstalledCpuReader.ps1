param([Parameter(Mandatory=$true)][string]$SourceDirectory,
      [Parameter(Mandatory=$true)][string]$ManifestFile,
      [Parameter(Mandatory=$true)][string]$ResultFile)
$ErrorActionPreference = 'Stop'
$taskName = 'MACH1DisplayControllerCpuReaderV2'
$installRoot = Join-Path ([Environment]::GetFolderPath('ProgramFiles')) 'MACH1DisplayControllerCpuV2'
$target = [IO.Path]::GetFullPath((Join-Path $installRoot 'CpuReader')).TrimEnd('\')
$backup = Join-Path $installRoot ('Backups\CpuReader-' + (Get-Date -Format 'yyyyMMdd-HHmmss') + '-' + [Guid]::NewGuid().ToString('N'))
$changed = @()
$copied = @()
try {
    $identity = [Security.Principal.WindowsIdentity]::GetCurrent()
    if (!(New-Object Security.Principal.WindowsPrincipal($identity)).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) { throw 'A atualização do leitor em Program Files exige confirmação UAC.' }
    $packageRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..')).TrimEnd('\')
    $source = [IO.Path]::GetFullPath($SourceDirectory).TrimEnd('\')
    $manifestPath = [IO.Path]::GetFullPath($ManifestFile)
    if (!$source.StartsWith($packageRoot + '\', [StringComparison]::OrdinalIgnoreCase) -or !$manifestPath.StartsWith($packageRoot + '\', [StringComparison]::OrdinalIgnoreCase)) { throw 'Origem deve estar no pacote publicado.' }
    foreach ($directory in @($installRoot, $target)) {
        $item = Get-Item -LiteralPath $directory
        if (($item.Attributes -band [IO.FileAttributes]::ReparsePoint) -ne 0) { throw 'Diretório instalado é um link.' }
        $acl = Get-Acl -LiteralPath $directory
        $ownerSid = $acl.GetOwner([Security.Principal.SecurityIdentifier]).Value
        if ($ownerSid -notin @('S-1-5-32-544','S-1-5-18')) { throw 'Proprietário inesperado no leitor instalado.' }
    }
    $scheduler = New-Object -ComObject Schedule.Service
    $scheduler.Connect()
    $task = $scheduler.GetFolder('\').GetTask($taskName)
    $definition = $task.Definition
    $action = $definition.Actions.Item(1)
    $expectedExe = Join-Path $target 'Mach1.CpuReader.exe'
    # Task Scheduler can return either an SID or an account name for UserId.
    # Resolve both forms before comparing the identity of the authorized user.
    $taskUser = $definition.Principal.UserId
    try {
        $taskSid = if ($taskUser -match '^S-1-') { (New-Object Security.Principal.SecurityIdentifier($taskUser)).Value }
                   else { (New-Object Security.Principal.NTAccount($taskUser)).Translate([Security.Principal.SecurityIdentifier]).Value }
    } catch { throw 'Não foi possível identificar o usuário da tarefa instalada.' }
    if ($definition.Actions.Count -ne 1 -or $action.Type -ne 0 -or $action.Path -ine $expectedExe -or
        $action.Arguments -or $action.WorkingDirectory -ine $target -or $definition.Triggers.Count -ne 0 -or
        $taskSid -ne $identity.User.Value -or $definition.Principal.RunLevel -ne 1 -or $definition.Principal.LogonType -ne 3) {
        throw 'A tarefa instalada não corresponde ao leitor aprovado.'
    }
    # Windows PowerShell 5.1 returns the JSON array as a single pipeline
    # object; wrapping that pipeline in @() creates a nested array.
    $manifest = Get-Content -LiteralPath $manifestPath -Raw | ConvertFrom-Json
    if (!$manifest.Count -or !($manifest | Where-Object Path -EQ 'Mach1.CpuReader.exe')) { throw 'Manifesto incompleto.' }
    foreach ($entry in $manifest) {
        $from = [IO.Path]::GetFullPath((Join-Path $source $entry.Path))
        $to = [IO.Path]::GetFullPath((Join-Path $target $entry.Path))
        if (!$from.StartsWith($source + '\', [StringComparison]::OrdinalIgnoreCase) -or !$to.StartsWith($target + '\', [StringComparison]::OrdinalIgnoreCase)) { throw 'Caminho fora do pacote ou do leitor instalado.' }
        $item = Get-Item -LiteralPath $from
        if (($item.Attributes -band [IO.FileAttributes]::ReparsePoint) -ne 0 -or (Get-FileHash -LiteralPath $from -Algorithm SHA256).Hash -ne $entry.SHA256) { throw 'Arquivo publicado não confere.' }
        $existed = Test-Path -LiteralPath $to
        if ($existed -and ((Get-Item -LiteralPath $to).Attributes -band [IO.FileAttributes]::ReparsePoint) -ne 0) { throw 'Destino instalado é um link.' }
        if (!$existed -or (Get-FileHash -LiteralPath $to -Algorithm SHA256).Hash -ne $entry.SHA256) {
            $changed += [pscustomobject]@{From=$from; To=$to; Relative=$entry.Path; Hash=$entry.SHA256; Existed=$existed}
        }
    }
    if ($task.State -eq 4) { $task.Stop(0) }
    $stopClock = [Diagnostics.Stopwatch]::StartNew()
    while ($task.State -eq 4 -and $stopClock.Elapsed.TotalSeconds -lt 10) { Start-Sleep -Milliseconds 200 }
    if ($task.State -eq 4) { throw 'O leitor ainda está ativo; atualização cancelada.' }
    if ($changed.Count) { New-Item -ItemType Directory -Path $backup | Out-Null }
    foreach ($entry in $changed) {
        $old = Join-Path $backup $entry.Relative
        if ($entry.Existed) {
            New-Item -ItemType Directory -Path (Split-Path -Parent $old) -Force | Out-Null
            Copy-Item -LiteralPath $entry.To -Destination $old
        }
        New-Item -ItemType Directory -Path (Split-Path -Parent $entry.To) -Force | Out-Null
        $copied += $entry
        Copy-Item -LiteralPath $entry.From -Destination $entry.To -Force
        if ((Get-FileHash -LiteralPath $entry.To -Algorithm SHA256).Hash -ne $entry.Hash) { throw 'Falha na verificação após cópia.' }
        & icacls.exe $entry.To /setowner '*S-1-5-32-544' | Out-Null
        if ($LASTEXITCODE -ne 0) { throw 'Não foi possível preservar o proprietário administrativo.' }
    }
    [pscustomobject]@{Success=$true; Task=$taskName; UpdatedFiles=$changed.Count; Backup=$backup; Location=$target} | ConvertTo-Json | Set-Content -LiteralPath $ResultFile -Encoding utf8
} catch {
    $updateError = $_.Exception.Message
    foreach ($entry in $copied) {
        try {
            if ($entry.Existed) { Copy-Item -LiteralPath (Join-Path $backup $entry.Relative) -Destination $entry.To -Force }
            elseif ($entry.To.StartsWith($target + '\', [StringComparison]::OrdinalIgnoreCase)) { Remove-Item -LiteralPath $entry.To -Force }
        } catch { $updateError += ' Falha ao restaurar arquivo: ' + $_.Exception.Message }
    }
    [pscustomobject]@{Success=$false; Error=$updateError} | ConvertTo-Json | Set-Content -LiteralPath $ResultFile -Encoding utf8
    exit 1
} finally { if ($identity) { $identity.Dispose() } }
