# MACH1 Display Controller

**Monitoramento de hardware no display do seu cooler, do seu jeito.**

[![Windows](https://img.shields.io/badge/Windows-10%20%7C%2011-0078D4?logo=windows)](https://www.microsoft.com/windows/)
[![.NET](https://img.shields.io/badge/.NET-10-512BD4?logo=dotnet)](https://dotnet.microsoft.com/)
[![Interface](https://img.shields.io/badge/Interface-WPF%20%2B%20MVVM-5C2D91)](src/Mach1.Desktop/)
[![Build](https://github.com/ThiagoBaso/MACH1-Controller/actions/workflows/offline.yml/badge.svg)](https://github.com/ThiagoBaso/MACH1-Controller/actions/workflows/offline.yml)
[![Licença](https://img.shields.io/badge/Licen%C3%A7a-MIT-green)](LICENSE)

O **MACH1 Display Controller** é uma aplicação para Windows que substitui o
software original no controle do display do **MACH1 Echo Digital P50i DIG**.
Ela lê informações da CPU e de GPUs NVIDIA e permite escolher o que aparece em
cada parte do visor, com perfis salvos e alternância automática.

O projeto combina uma interface desktop com leitura de sensores, comunicação
USB HID e análise do protocolo do dispositivo. Foi desenvolvido de forma
independente e não é um produto oficial da MACH1.

> **Escopo:** o aplicativo controla o display. Ele não altera a velocidade da
> ventoinha, curvas de fan, RGB ou firmware e não exibe imagens no painel.

## Visão geral

![Tela Visão geral do MACH1 Display Controller com display conectado e leituras de CPU e GPUs](docs/images/visao-geral.png)

*Visão geral com sensores reais e display conectado.*

## O que é possível fazer

- **Escolher o que aparece:** configure separadamente a barra, o número superior
  e o número inferior, selecionando a métrica e o dispositivo em cada campo.
- **Acompanhar o hardware:** use temperatura (°C), potência (W) ou utilização
  (%), conforme os sensores disponíveis no computador.
- **Criar perfis:** salve combinações para CPU, GPU ou uma visão mista; organize,
  favorite e alterne entre perfis habilitados por intervalos definidos.
- **Identificar GPUs:** placas NVIDIA são vinculadas por identidade estável
  (UUID ou PCI), sem depender da ordem de enumeração.
- **Manter o app por perto:** use a bandeja do Windows, inicie minimizado e,
  se desejar, configure a abertura após o login.
- **Acompanhar o estado:** consulte a prévia do visor, as leituras disponíveis,
  a conexão USB e mensagens de erro na interface.

O desenvolvimento foi realizado com um computador equipado com Intel Core
i5-12400F, RTX 3070 e RTX 3060 Ti. As opções disponíveis variam de acordo com
o hardware, os drivers e os sensores acessíveis em cada máquina.

## Como funciona

```mermaid
flowchart LR
    CPU["CPU · LibreHardwareMonitor"] --> S["Leitura de sensores"]
    GPU["GPUs NVIDIA · NVML"] --> S
    S --> P["Perfil: barra + dois números"]
    P --> V["Validação das leituras"]
    V --> E["Codificador HID"]
    E --> Q["Fila de envio USB"]
    Q --> D["Display MACH1"]
    P --> UI["Interface WPF · prévia e configuração"]
```

O aplicativo coleta as leituras, aplica o perfil selecionado e transforma os
valores em comandos HID tipados para o visor. A interface e a leitura dos
sensores são separadas da comunicação USB, permitindo testar a lógica com um
dispositivo simulado.

Para evitar números inventados, um perfil não é enviado quando um sensor
necessário está ausente, ambíguo, inválido ou com leitura antiga. O visor físico
pode continuar mostrando o último valor recebido até uma nova atualização válida.

### Sobre o visor físico

O painel possui limitações próprias: o ícone **W do campo inferior permanece
aceso** mesmo quando esse campo exibe outra métrica. A barra usa os níveis
seguros implementados (`0x30`, `0x40` e `0x50`); valores fora da faixa são
limitados. A prévia da interface é uma representação do conteúdo, não uma
reprodução exata do painel físico.

## Requisitos

- Windows 10 ou 11, **64 bits**.
- Cooler **MACH1 Echo Digital P50i DIG** conectado por USB para usar o display.
- Driver NVIDIA e NVML disponíveis para leituras das GPUs NVIDIA.
- Para algumas leituras da CPU, acesso apropriado ao LibreHardwareMonitor e ao
  PawnIO pode ser necessário. A disponibilidade de cada sensor depende do hardware.
- O software original MACH1 DIG deve estar fechado, inclusive na bandeja, para
  evitar disputa pelo dispositivo USB.

O pacote publicado é **self-contained**: para usá-lo, não é necessário instalar
o SDK do .NET, Python ou manter um servidor HTTP de sensores em execução.

## Instalação e primeiros passos

O projeto ainda não possui uma release pública com instalador anexado. Enquanto
isso, o MSI e o ZIP podem ser gerados a partir do código ou obtidos como
artefatos de uma execução bem-sucedida do [GitHub Actions](https://github.com/ThiagoBaso/MACH1-Controller/actions/workflows/offline.yml)
— o download de artefatos pode exigir login no GitHub.

1. Instale o MSI ou extraia o ZIP completo em uma pasta. O MSI instala o programa
   para o usuário atual e cria um atalho no menu Iniciar.
2. Feche o MACH1 DIG e abra o **MACH1 Display Controller**. O aplicativo tenta
   carregar os sensores e o perfil salvo, validando o dispositivo e as leituras.
3. Em **Sensores**, confira se CPU e GPU apresentam leituras disponíveis.
4. Em **Perfis**, escolha uma métrica e um dispositivo para cada campo. Você
   também pode usar um modelo de preenchimento rápido e revisar os vínculos.
5. Clique em **Salvar e usar perfil**. Em **Configurações**, ajuste a bandeja,
   o intervalo de atualização e o início com o Windows conforme sua preferência.

> O instalador desta versão não possui assinatura digital. Faça o download
> apenas de uma fonte em que você confie. A versão do código é **1.1.3**.

### Leitura da CPU e autorização do Windows

Se a CPU precisar de privilégios para fornecer leituras, o aplicativo pode usar
um leitor auxiliar separado. Para configurar a tarefa que inicia esse leitor sob
demanda, feche o aplicativo e execute:

```text
%LOCALAPPDATA%\Programs\MACH1 Display Controller\CpuSetup\scripts\Configurar leitor da CPU.cmd
```

Confirme o UAC quando solicitado. A configuração instala o leitor em uma pasta
protegida e registra uma tarefa para a sessão do usuário; a janela principal
permanece sem elevação. Se a tarefa não estiver disponível ou não passar nas
verificações, o aplicativo pode solicitar UAC para um leitor temporário. A tarefa
de leitura da CPU é separada da opção de iniciar o aplicativo com o Windows.

## Segurança e limites

- A comunicação aceita apenas a identidade e a coleção HID verificadas para o
  projeto; um nome USB semelhante não é suficiente para selecionar o dispositivo.
- Os comandos passam por um codificador com operações definidas e por uma fila
  serializada, com intervalo mínimo de um segundo na operação contínua.
- Em falhas de conexão, a versão 1.1.3 utiliza tentativas com espera progressiva;
  o comando que falhou não é simplesmente reenviado. Consulte os detalhes em
  [inicialização e reconexão](docs/13_STARTUP_RECOVERY.md).
- Testes automatizados, smoke test e geração do instalador usam simulação e não
  enviam comandos ao cooler. A validação em hardware real continua importante,
  especialmente após mudanças de drivers, Windows ou conexão USB.
- O projeto não executa ferramentas de atualização de firmware e não instala
  drivers USB de terceiros como parte do instalador.

## Tecnologias

| Área | Tecnologia |
| --- | --- |
| Aplicação desktop | C#, .NET 10, WPF e MVVM |
| Sensores da CPU | LibreHardwareMonitorLib |
| Sensores NVIDIA | NVML |
| Comunicação | USB HID e codificador de comandos tipados |
| Testes | xUnit, transporte simulado e smoke test WPF |
| Distribuição e CI | MSI com WiX, ZIP self-contained e GitHub Actions |

O código está organizado em projetos para domínio (`Mach1.Core`), sensores
(`Mach1.Sensors`), comunicação (`Mach1.Hid`), aplicação (`Mach1.Application`),
interface (`Mach1.Desktop`) e leitor auxiliar de CPU (`Mach1.CpuReader`). Os
testes ficam em [`tests/`](tests/).

## Compilar e testar

Para desenvolver, use Windows x64 e o SDK indicado em [`global.json`](global.json)
(10.0.405, com `latestPatch`). No PowerShell, na raiz do repositório:

```powershell
./scripts/Build.ps1
./scripts/Smoke.ps1
./scripts/Publish.ps1 -SkipBuild
./scripts/Installer.ps1 -SkipPublish
./scripts/Verify-Package.ps1
```

O build executa os testes automatizados; o smoke test exercita a interface e os
perfis com dados simulados. A publicação gera arquivos em `artifacts/`, incluindo
ZIP, MSI e licenças. O instalador não é executado durante a geração.

Para executar build e testes diretamente com o SDK:

```powershell
dotnet restore Mach1DisplayController.sln --configfile NuGet.Config --locked-mode
dotnet build Mach1DisplayController.sln -c Release --no-restore
dotnet test tests/Mach1.Tests/Mach1.Tests.csproj -c Release --no-build --no-restore
```

As referências originais de engenharia reversa foram preservadas localmente e
não são distribuídas neste repositório. O inventário e as decisões técnicas
permanecem disponíveis na documentação.

## Documentação

- [Arquitetura](docs/02_ARCHITECTURE.md) · [Protocolo HID](docs/03_HID_PROTOCOL.md)
- [Sensores e perfis](docs/04_SENSORS_PROFILES.md) · [Segurança e testes](docs/06_SAFETY_TESTS.md)
- [Fontes e evidências](docs/08_REFERENCES_AND_EVIDENCE.md) · [Decisões e riscos](docs/09_DECISIONS_RISKS.md)
- [Resultados de validação](docs/VALIDATION_RESULTS.md) · [Checklist de hardware](docs/HARDWARE_VALIDATION_CHECKLIST.md)

**Licença:** [MIT](LICENSE) para o código desenvolvido neste projeto. As
dependências possuem suas próprias licenças; consulte [avisos de terceiros](THIRD_PARTY_NOTICES.md)
e [dependências](docs/DEPENDENCIES.md).
