# MACH1 Display Controller

Aplicativo Windows 10/11 x64 em C#/.NET 10 LTS, WPF e MVVM para o display
do MACH1 Echo Digital P50i DIG. Controla números, barra segura e °C/°F.
Não controla fan, firmware, RGB, letras ou imagens.

Versão atual: **1.1.2**. Por escolha expressa do usuário, ao iniciar o aplicativo
lê sensores reais e tenta aplicar o perfil salvo ao display automaticamente.
Build, testes e smoke continuam usando exclusivamente simulação e não enviam HID.
O produto não precisa do MACH1 DIG, Python nem servidor HTTP LHM.

## Usar

1. Execute `Mach1.Desktop.exe` na pasta publicada (no checkout,
   `artifacts/publish/win-x64/`) ou instale o MSI
   versionado em `artifacts/`. A publicação é self-contained, sem exigir .NET instalado.
2. Visão geral mostra leituras, estado do USB, perfil e último envio real.
   O envio começa automaticamente somente após validar dispositivo e sensores.
3. Perfis permite criar, editar, excluir, favoritar, ordenar, escolher sensores
   independentes e configurar duração/unidade. Use **Salvar perfil** e **Usar**.
   Para vincular rapidamente, escolha o modelo (misto/CPU/GPU), pressione
   **Preencher vínculos**, revise os três sensores e use **Salvar e usar perfil**.
   Cada campo possui dois seletores: tipo de métrica (temperatura, W ou %) e
   dispositivo. O preenchimento edita os campos; a prévia não transmite dados.
   Ative alternância e salve preferências
   para rodar os perfis habilitados na ordem da lista.
4. Os sensores reais são iniciados automaticamente. Se o perfil usar CPU e o
   acesso normal não fornecer temperatura, o Windows solicitará UAC para um
   processo auxiliar exclusivo da CPU. A janela principal não é elevada.
   Sem autorização UAC, o perfil que depende da CPU aguarda leitura válida.
5. Em Perfis, gere presets dos sensores atuais ou revincule cada campo. Preset
   misto: barra CPU, número superior RTX 3070, inferior RTX 3060 Ti. GPU é
   persistida por UUID ou PCI, nunca GPU0/GPU1. Seleção ambígua permanece sem vínculo.
6. Feche o MACH1 DIG, inclusive na bandeja. Falhas de HID bloqueiam envios e
   exigem recuperação manual; o dispositivo e a integridade das leituras são
   verificados antes do envio. Consulte o [checklist](docs/HARDWARE_VALIDATION_CHECKLIST.md).

O ícone inferior **W permanece fixo**, inclusive se você exibir temperatura.
O layout da prévia é indicativo: não foram fornecidas imagem ou medidas do painel.
A barra limita em 0x30/0x40/0x50 e pode saturar. Não existe modo experimental
acima de 0x50. Sensores ausentes, inválidos, antigos ou duplicados bloqueiam
atualização do perfil; o último valor físico pode permanecer no painel.

## Bandeja, início e configuração

Minimizar e fechar para bandeja são configuráveis. No menu da bandeja,
**Sair** encerra e libera recursos; segunda instância traz a janela existente.
Iniciar minimizado funciona por preferência ou `--minimized`.

Iniciar com Windows é opt-in: marque a opção e pressione **Aplicar início com
Windows**, aceitando a confirmação. Usa somente HKCU Run após login, sem tarefa
agendada nem serviço. Importar JSON não registra inicialização. Conforme a
configuração do PawnIO, o Windows ainda pode pedir UAC ao abrir para leitura da CPU.

### Leitor de CPU sem UAC repetido

A versão 1.1.2 inclui um leitor CPU separado e uma configuração opcional de
tarefa sob demanda. Para configurá-la, feche o aplicativo, abra a pasta de
instalação (`%LOCALAPPDATA%\Programs\MACH1 Display Controller`), entre em
`CpuSetup\scripts` e execute **Configurar leitor da CPU.cmd**. Confirme o UAC
do Windows. A tarefa executa somente o leitor fixo, instalado em `Program Files`;
ela não transmite HID nem registra início do aplicativo no login. A leitura
funciona apenas na sessão interativa do usuário configurado. O programa valida
a definição e permissões da tarefa e a origem do processo antes de aceitar dados.

O leitor preparado e a instalação ainda precisam de validação completa no
computador de destino. Se a tarefa não estiver disponível ou não passar na
validação, o aplicativo usa o leitor temporário com UAC. A instalação não
atualiza nem remove uma tarefa ou pasta preexistente com o mesmo nome.
Na atualização da versão 1.1.1, execute novamente a configuração: a versão
1.1.2 usa uma tarefa e pasta separadas para o leitor que também fornece potência.
A tarefa anterior não é removida automaticamente.

Configuração: `%LOCALAPPDATA%/MACH1DisplayController/settings.json`, esquema 2,
gravação atômica, backup `.bak`, migração de esquema 1 e rejeição de versões futuras.
Arquivo corrompido é preservado e carrega padrões seguros. Logs locais em `logs/`,
até quatro arquivos de aproximadamente 1 MB, sem USB bruto ou identidade do usuário.
Configuração exportada contém IDs de sensores; relatório diagnóstico remove IDs,
processos e caminhos locais. Preferências só são gravadas com as ações Salvar.

## Build, testes e distribuição

Requer Windows x64 e SDK .NET 10.0.405 (global.json). Se existir `.tools/dotnet`,
os scripts usam esse SDK local. Pacotes NuGet têm lockfiles e fonte única nuget.org.
Abra PowerShell no repositório e execute os scripts conforme a política de scripts
da sua organização (sem alterar a política persistente):

```powershell
./scripts/Build.ps1
./scripts/Smoke.ps1
./scripts/Publish.ps1
./scripts/Installer.ps1 -SkipPublish
```

Equivalentes para build/test sem scripts:

```powershell
dotnet restore Mach1DisplayController.sln --configfile NuGet.Config --locked-mode
dotnet build Mach1DisplayController.sln -c Release --no-restore
dotnet test tests/Mach1.Tests/Mach1.Tests.csproj -c Release --no-build --no-restore
dotnet publish src/Mach1.Desktop/Mach1.Desktop.csproj -c Release -r win-x64 --self-contained true
```

`--smoke-test` abre as telas, exercita perfis e preview com fake, salva dados
isolados ao lado do executável em `smoke-data/` e encerra. Não carrega sensores
reais, não descobre HID nem registra login. Não usar esse parâmetro para operação normal.

Publish produz diretório, ZIP e licenças. Installer usa WiX 6.0.2 em `.tools/wix`
e produz MSI por usuário; não instala nem executa o aplicativo durante build.
Não há assinatura digital/certificado de distribuição nesta versão.
Resultados reais: [VALIDATION_RESULTS.md](docs/VALIDATION_RESULTS.md).

## Instalar, atualizar e remover

O MSI instala em `%LOCALAPPDATA%/Programs/MACH1 Display Controller`, adiciona
atalho ao menu Iniciar e entrada em Aplicativos instalados. Não habilita login,
hardware ou drivers. Feche o controlador pelo menu Sair antes de atualizar.
Desinstale em Configurações do Windows → Aplicativos; o MSI remove seu atalho
e o valor Run próprio, preservando configuração/logs pessoais. Para remover todos
os dados, exclua manualmente a pasta de configuração depois de sair.
O ZIP funciona sem instalação; mantenha todos os arquivos juntos.

## Solução de problemas

- **Sem CPU:** confirme sensores reais e permissões LHM. Não preencha zeros.
  A UI permanece normal; não existe autoelevação ou instalador de driver adicional.
  O diagnóstico informa se PawnIO está cadastrado e se o processo está elevado;
  driver presente não garante acesso. Não reinstale nem altere permissões para
  tentar corrigir isso sem entender a causa. Enquanto a CPU não fornecer
  temperatura, use um modelo RTX 3070 ou RTX 3060 Ti, que independe da CPU.
  No computador analisado, uma leitura pontual com UAC retornou CPU Package
  válido; a opção de leitura com UAC foi adicionada na versão 1.0.2.
- **Sem GPU:** verifique driver NVIDIA/NVML e a identidade no catálogo. Depois
  de trocar placa/driver/slot, revincule manualmente se o ID tiver mudado.
- **Coleção ausente/ambígua:** apenas 1A2C:4D84 MI_01/Col07 FF01/0001 é aceita.
  Nome USB Gaming Keyboard não basta. Não escolha outra coleção.
- **Capabilities 65:** acesso bloqueado de propósito; precisa de investigação
  do descritor e teste físico autorizado. Não há fallback ou padding automático.
- **Erro 0x1F/acesso negado:** sessão bloqueia após a falha; feche MACH1 DIG e
  investigue permissões/estado do hardware. O histórico elevado é evidência do
  usuário, não causa exclusiva comprovada. Não reconectar em loop.
- **Recuperação:** botão explícito retorna ao fake pausado. Se uma chamada nativa
  continuar pendente, recuperação/reabertura são recusadas. Não crie outra instância.
- **Suspensão/USB:** suspensão/retomada revoga consentimento; desconexão ao enviar
  gera latch. Nenhuma reconexão ocorre sem escolha manual.

## Fontes e limitações de evidência

As referências originais foram preservadas localmente em `reference/` e não são
distribuídas no repositório. Com uma cópia local disponível, execute
`scripts/Verify-References.ps1` para conferir os hashes. Os docs originais,
capturas pcapng e binário proprietário não estavam no checkout analisado.
Consulte [inventário](docs/REFERENCE_INVENTORY.csv),
[evidências](docs/08_REFERENCES_AND_EVIDENCE.md),
[decisões](docs/09_DECISIONS_RISKS.md) e [licenças](docs/DEPENDENCIES.md).
Testes automatizados não homologam o painel físico ou privilégios do Windows.
