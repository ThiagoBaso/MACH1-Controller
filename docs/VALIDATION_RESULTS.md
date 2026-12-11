# Resultados reais — 11/12/2026

## Alterações 1.1.1

Build compilou a solução com leitor CPU separado. **73 testes passaram**,
inclusive três sensores idênticos nos três campos, migração segura dos
presets antigos e rejeição de tarefas modificadas/ACLs inseguras. O smoke WPF
salvou e avaliou a mesma GPU na barra e nos dois campos, sem acesso a hardware.

Tentativa de instalar a tarefa autorizada foi cancelada pelo Windows; o usuário
informou que a janela UAC não apareceu. Foi conferido que pasta protegida e tarefa
não existem. A instalação, a leitura real pela tarefa e atualização física com
valores repetidos permanecem não verificadas. Não houve HID nesta etapa. Restore
exibiu NU1900 por indisponibilidade temporária de auditoria NuGet nesta sessão;
os pacotes estavam em cache e os testes concluíram. Ver docs/12.

## Alterações 1.1.0

Conforme pedido posterior do usuário, o programa normal tenta iniciar sensores
reais e o HID automaticamente, sem confirmação de sessão; execução offline
de smoke/testes continua isolada. O helper CPU continua submetido ao UAC do
Windows. Não foi criada tarefa nem mudado o registro de inicialização da máquina.

Os seletores de perfil separam tipo de métrica e dispositivo, mantendo IDs
persistidos; aba Diagnóstico e botões de teste foram removidos. Falha HID gera
marcador local que bloqueia novas tentativas após reiniciar até recuperação manual.
A inicialização real contínua dessa versão ainda não foi executada nem testada
com o cooler durante o desenvolvimento. Os testes abaixo usam apenas fakes.
Build Release concluído com 0 avisos e 0 erros; **67 testes aprovados**. Smoke WPF
testou os dois seletores, inclusive alteração de temperatura para potência com
GPU selecionada, preview e o bloqueio de acessos reais. O instalador de início
automático do Windows não foi executado; nenhuma tarefa, serviço ou chave Run
foi alterada. Um teste físico anterior confirmou apenas os envios únicos.

## Correção 1.0.2 — CPU

O usuário autorizou um teste pontual elevado por UAC. A primeira tentativa não
iniciou o runtime (código -2147450730) e não leu sensores. Uma segunda tentativa
com diagnóstico self-contained executou elevada e retornou **CPU Package 39 °C**
e **Core Max 39 °C**, sem acessar HID. Isso confirma que a LHM pode ler a CPU
neste computador com o processo elevado; não prova a causa exata da restrição.

Foi criado um auxiliar CPU com UAC somente por ação explícita e limitado à sessão.
Um teste WPF usa processos/pipe reais com fonte CPU simulada para verificar
handshake por PID, transporte e encerramento; não testa UAC ou PawnIO reais.
A seleção agora oferece uma única temperatura geral da CPU e preserva o ID
original do sensor; 0 W da CPU é marcado indisponível. A configuração pessoal
e o estado de autorização HID não são alterados automaticamente.

Build Release: 0 avisos/erros; 63 testes aprovados; smoke WPF/fake passou.
O produto com auxiliar UAC, a instalação/upgrade e envio contínuo ainda precisam
ser testados pelo usuário. Nenhuma transmissão HID foi feita nesta etapa.

## Correção 1.0.1

Build Release sem erros/avisos e **60 testes aprovados**. Novos testes cobrem
seleção CPU sem confundir potência/GPU, múltiplas CPUs ambíguas, campos
demonstrativos após troca de fonte, mensagens específicas e CPU ausente sem
bloquear perfis GPU independentes.

Smoke WPF passou com navegação das cinco páginas, edição/persistência, fake
ligar/OFF, segunda instância e barreiras contra HID/sensores reais/login.
Inclui popup aberto e limite de altura, rótulo legível em vez de representação
de debug, contraste ≥4,5:1 de itens do popup e texto dos botões habilitados.
Um provider falso reproduz IDs de sensores reais com CPU nula: bloqueia o
misto, mantém GPUs disponíveis e permite prévia GPU independente. Esses dados
são rotulados como cenário de teste e nunca chegam ao HID real.

Capturas executadas em `smoke-dashboard.png`, `smoke-profiles.png`,
`smoke-sensor-popup.png`, `smoke-sensors.png` e `smoke-missing-cpu.png` no
diretório de build; cópias de revisão em `artifacts/ui-review-1.0.1/`.
O primeiro restore encontrou NU1900 por rede restrita; a restauração com
acesso à rede resolveu a consulta, sem suprimir avisos ou atualizar bibliotecas.
O diagnóstico local e os passos operacionais estão em 10_UI_AND_SETUP_FIX_1.0.1.md.

NVIDIA-SMI foi usado apenas para consultar nomes e temperaturas, confirmando
as duas GPUs. Nenhum comando HID, leitura CPU elevada ou alteração de driver,
privilégios, login/tarefas foi executado. Configuração pessoal inspecionada
somente em leitura. Não se afirma que o visor físico foi homologado.

Os resultados abaixo registram a entrega 1.0.0 original e permanecem como histórico.

Ambiente: Windows x64, SDK .NET 10.0.405 extraído localmente em `.tools/dotnet`,
runtime 10.0.16. O SDK não estava instalado originalmente; o ZIP oficial foi
baixado e o SHA-512 comparado ao manifesto oficial Microsoft antes de extrair.
Nenhum instalador global de SDK foi executado.

## Comandos e resultados

| Etapa | Comando | Resultado |
|---|---|---|
| Restore | `dotnet restore Mach1DisplayController.sln --configfile NuGet.Config --locked-mode` | 6 projetos, sucesso |
| Build | `dotnet build Mach1DisplayController.sln -c Release --no-restore` | sucesso, 0 erros, 0 avisos |
| Testes | `dotnet test tests/Mach1.Tests/Mach1.Tests.csproj -c Release --no-build --no-restore` | 54 aprovados, 0 falhas, 0 ignorados |
| WPF | `scripts/Smoke.ps1` | 5 abas, criar/editar/salvar perfil, prévia, ligar/OFF fake e segunda instância, sucesso |
| Publish | `scripts/Publish.ps1 -SkipBuild` | self-contained win-x64, diretório + ZIP e avisos |
| Smoke publicado | cópia isolada de `artifacts/publish/win-x64/Mach1.Desktop.exe --smoke-test` | sucesso com DOTNET_ROOT apontando a runtime inexistente; usa runtime incluído |
| MSI | `scripts/Installer.ps1 -SkipPublish` | WiX 6.0.2, MSI x64 por usuário gerado; instalação não executada |
| Integridade | `scripts/Verify-References.ps1` | 16 hashes SHA-256 preservados |
| Inspeção MSI | WindowsInstaller.OpenDatabase modo 0 | ProductVersion 1.0.0, ALLUSERS ausente; única custom action de limpeza com token do usuário |
| Pacotes | `scripts/Verify-Package.ps1` | MSI e ZIP inspecionados sem instalar: runtime/docs/licenças presentes, sem ferramentas proprietárias ou dados de smoke |

Scripts foram invocados em PowerShell com política de execução limitada ao
processo de execução dos scripts; nenhuma política persistente do Windows foi
alterada. A restauração/download precisou de acesso de rede fora do sandbox.
Não foram alterados privilégios da aplicação, serviços, drivers, tarefas ou login.

Evidências locais: `artifacts/test-results/offline.trx`, `artifacts/installer-build.log`,
`artifacts/installer.wxs`, lockfiles de cada projeto e `licenses/packages.csv`
na publicação. Smoke gera `smoke-dashboard.png` e dados isolados em `smoke-data/`
ao lado do executável. Esses dados são demonstrativos e não integram o pacote.
O smoke da publicação foi executado em `artifacts/published-smoke/`, mantendo
a pasta publicável intacta. Resultado em `artifacts/published-smoke-result.txt`.
Hashes dos artefatos finais em `artifacts/SHA256SUMS.txt`.

## Cobertura comprovada

Comparação de cada byte dos frames, exemplos 036/004, 039/050, 095°F/002, OFF,
39 linhas reais do CSV derivado; rounding e limites; conversão de temperatura;
barra segura e rejeição de extensão; bindings independentes; GPU reordenada;
sensores ausentes, duplicados, negativos, não finitos, futuros e antigos;
tipos/unidades e saturação; presets ambíguos; rotação e perfis desativados;
pipeline sensor simulado → perfil → frame → encoder → fila → fake;
seleção HID/coleção/capabilities; intervalo mínimo e serialização;
cancelamento e leitura expirada na fila; latch 0x1F e timeout; troca de modo
não remove latch; chamada pendente impede recuperação; shutdown idempotente;
JSON roundtrip, backup, corrupção, cancelamento atômico, migração e validação;
logs rotacionados sem mensagens pessoais da exceção.

O smoke WPF usa a mesma aplicação com modo offline restrito; bloqueia sensores
reais, HID e escrita de login. Abre e monta as abas e exercita comandos fake.
Teste de segunda instância usa mutex/evento separados do modo normal e não
altera configurações do usuário. O smoke também verifica bindings WPF, persistência
do perfil, prévia OFF após outro ciclo e rejeita os comandos de HID/sensores reais,
diagnóstico nativo e início com Windows antes de qualquer confirmação/acesso.
Alto contraste, leitor de tela e escala
exigem avaliação manual de acessibilidade além do layout executado.

## Problemas encontrados e corrigidos

- Fontes ausentes: README/docs originais e `references/` não existiam; a pasta
  real era `reference/`. Inventariada sem mover/modificar seus arquivos.
- Ambiente sem SDK; downloads inicialmente bloqueados pelo sandbox e restore
  tentou ler NuGet.Config do usuário. SDK/pacotes locais e fonte explícita resolveram.
- Primeira compilação: aviso de DPI herdado de WinForms; substituído por
  ApplicationHighDpiMode, com build final sem avisos.
- Primeira rodada: 48 testes aprovados e 2 falhas de dados InlineData int para
  double nullable; corrigidas. Suíte ampliada posteriormente para 54 casos.
- Smoke visual revelou estilo implícito Window não aplicado à classe derivada;
  estilo explicitado e captura de tela reinspecionada.
- Primeiro MSI: WiX recusou GUID automático para componente com arquivo e
  keypath de registro; GUID estável por caminho resolveu, sem suprimir validação.
- Build após publish revelou inconsistência RID dos lockfiles; declarar
  win-x64 na solução preservou restore bloqueado antes/depois de publish.
- Revisão de segurança adicionou cancelamento do worker pendente após timeout,
  revalidação da idade após a espera e proibição de comandos após Dispose.
- Registro pós-login respeita a preferência Iniciar minimizado, sem forçar
  esse argumento no valor Run. A escrita no registro não foi executada.

## Não executado

Não houve descoberta/envio HID real, leitura LHM/NVML física, execução dos
protótipos, firmware, instalação de drivers, elevação da UI, registro de login,
instalação/desinstalação do MSI ou alteração de tarefas. A branch de limpeza
de login do desinstalador foi inspecionada, sem execução. CI foi escrito,
não executado em GitHub. Não havia `.git`; não foram criados commits.

Hardware e integração do Windows aguardam autorização/validação humana conforme
HARDWARE_VALIDATION_CHECKLIST.md. O conflito 64/65 continua deliberadamente
bloqueante se o descritor físico não declarar 64 bytes e ID07.
# Correção da potência da CPU — 11/12/2026

Na versão 1.1.1 o usuário confirmou temperatura protegida disponível e potência
da CPU ausente; potência das GPUs estava disponível. O auxiliar protegido
transmitia apenas temperatura. Na versão 1.1.2 ele passa a transmitir também
a potência agregada, quando fornecida e válida pelo LHM. A identidade deve
corresponder a um sensor local único; leituras inválidas ou antigas são rejeitadas.
`scripts/Build.ps1 -SkipRestore`: compilação bem-sucedida e 74 testes aprovados;
NU1900 indica indisponibilidade da consulta online de vulnerabilidades NuGet.
O teste com potência real da CPU e instalação da nova tarefa permanecem pendentes.

