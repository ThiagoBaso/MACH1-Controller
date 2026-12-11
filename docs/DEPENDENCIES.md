# Dependências e redistribuição

SDK usado: .NET 10.0.405 Windows x64, runtime 10.0.16. SDK local em .tools,
sem instalação global. Pacotes e hashes fixados em packages.lock.json por projeto.
Restore de rotina usa --locked-mode; alteração de dependência exige revisão.

Dependência de produto direta: LibreHardwareMonitorLib 0.9.6, MPL-2.0, assembly
não modificado. Acesso direto de CPU sem servidor HTTP. Referência de origem
do NuGet: commit 3d331e3370efb858411f19511373eff65a218701 no
[repositório LHM](https://github.com/LibreHardwareMonitor/LibreHardwareMonitor).
Código-fonte e licença disponíveis nesse commit/tag v0.9.6. Ao redistribuir,
manter os avisos, o texto MPL e o acesso ao código-fonte correspondente.

Closure observada no restore (metadados nuspec revisados):

| Pacote | Versão | Licença |
|---|---|---|
| LibreHardwareMonitorLib | 0.9.6 | MPL-2.0 |
| BlackSharp.Core | 1.0.7 | MPL-2.0 |
| DiskInfoToolkit | 1.1.2 | MPL-2.0 |
| RAMSPDToolkit-NDD | 1.4.2 | MPL-2.0 |
| HidSharp | 2.6.4 | Apache-2.0, texto LICENSE.txt do pacote |
| Mono.Posix.NETStandard | 1.0.0 | MIT/BSD, licença upstream indicada pelo nuspec |
| System.IO.FileSystem.AccessControl | 5.0.0 | MIT |
| System.IO.Ports / runtime.*.System.IO.Ports | 10.0.3 | MIT |
| System.Management | 10.0.2 | MIT |

Somente CPU é habilitada em Computer; controladores, discos, RAM, motherboard,
rede e GPU LHM são desabilitados. As dependências transitivas permanecem no
pacote por compatibilidade da biblioteca. HidSharp não é usado pelo transporte
MACH1; o HID do produto é Win32 próprio com seleção estrita.

Os textos completos e nuspecs são copiados por Collect-Licenses.ps1; o manifesto
de publicação licenses/packages.csv discrimina a closure realmente resolvida.
Pacotes de runtime de outras plataformas podem constar do grafo NuGet sem
constar do payload Windows. Arquivos LICENSE.txt/ThirdPartyNotices.txt do
runtime self-contained também devem ser preservados.

NVML pertence ao driver NVIDIA já instalado; nada de NVIDIA é redistribuído.
Ausência de UUID usa PCI, ausência de ambos bloqueia a GPU. DLL é carregada
somente de System32. Não há download automático de driver.

Ferramentas apenas de desenvolvimento: xUnit 2.9.3 e runner 3.0.2 (Apache-2.0),
Microsoft.NET.Test.Sdk 17.14.1 (MIT), WiX Toolset 6.0.2 (MS-RL e avisos upstream).
WiX gera MSI sem instalador de driver ou serviço. Uma custom action de
desinstalação chama exclusivamente `--uninstall-cleanup` para remover o valor
Run próprio no HKCU; retorna antes de inicializar sensores/UI/HID. Ela não é
executada em build, instalação ou upgrade. Verificar
as condições comerciais/maintenance do WiX antes de adotar em organização:
[WiX maintenance fee](https://docs.firegiant.com/wix/oss-maintenance-fee/).
Este registro técnico não substitui avaliação jurídica de distribuição comercial.
