# PROMPT MESTRE — Codex / MACH1 Display Controller

Você atuará como **engenheiro principal de software desktop Windows, especialista em C#/.NET, WPF, sensores de hardware e USB HID**. Desenvolva **do início ao fim** um aplicativo Windows de qualidade de produção que substitua completamente o MACH1 DIG, utilizando a engenharia reversa já feita. Você tem acesso a este repositório e à pasta existente `references/`.

**Leia integralmente nesta ordem, antes de programar:** `AGENTS.md`, `README.md`, `docs/01_PRODUCT_REQUIREMENTS.md`, `docs/02_ARCHITECTURE.md`, `docs/03_HID_PROTOCOL.md`, `docs/04_SENSORS_PROFILES.md`, `docs/05_UI_UX.md`, `docs/06_SAFETY_TESTS.md`, `docs/07_DELIVERY_PLAN.md`, `docs/08_REFERENCES_AND_EVIDENCE.md`, `docs/09_DECISIONS_RISKS.md`. Faça um inventário real do conteúdo de `references/`, sem supor que arquivos listados no índice necessariamente existem. **Não altere os arquivos de `references/`.** Se existir `DeviceDriver.exe`, analise-o apenas de forma estática, sem executá-lo ou redistribuí-lo.

## 1. Contexto e descobertas que você deve preservar

O hardware é o **MACH1 Echo Digital P50i DIG**, conectado ao header USB interno da placa-mãe. No Windows, a interface associada ao display é reportada como `USB Gaming Keyboard` da SEMICO, com:

- VID `0x1A2C`, PID `0x4D84`.
- Interface `MI_01`, HID collection `Col07`.
- `usage_page = 0xFF01`, `usage = 0x0001`.
- `HidD_SetFeature`, `Report ID = 0x07`, relatório USB observado de **64 bytes**.
- Outros collections com o mesmo VID/PID pertencem à família de teclado/consumer control: **não os abra para escrita**.

O formato normal está documentado em `docs/03_HID_PROTOCOL.md`. Os bytes 1–3 representam o primeiro número em três algarismos decimais (cada byte numérico 0..9), o byte 4 representa barra e unidade, e bytes 5–7 representam o segundo número; bytes 8–63 são zero nos frames normais. Exemplo real: `07 00 03 06 30 00 00 04` + 56 zeros exibiu `036 °C / 004 W`. `0x30` acendeu quatro blocos, e `0x40` cinco blocos; mudar `0x30` para `0x31` alternou °C para °F e o ícone mudou fisicamente de posição. Existe o comando de apagamento total `07` + 63 zeros. Não existem comandos confirmados para desligamento parcial, letras, ícones arbitrários, imagens, RGB ou controle de ventilador.

**Atenção à inconsistência 64/65:** o binário do fabricante aparentemente passa `0x41` (65) como comprimento a uma chamada HID, enquanto a captura USB e o Python que funcionou usam 64. **Não assuma o comprimento correto do buffer .NET sem estudar descritores e API.** Testes só com fake até ser autorizado um teste físico pontual.

O próprio MACH1 DIG inclui manifesto que requer administrador. Nossos scripts Python falharam com `HidD_SetFeature 0x1F` em alguns testes sem elevação; como administrador, o envio personalizado e o monitoramento contínuo da RTX 3070/RTX 3060 Ti funcionaram. O controlador chegou a travar e só voltou com desligamento elétrico completo: **hardware safety é requisito de primeira classe**. A elevação foi importante, mas não atribua causalidade exclusiva sem comprovar.

## 2. Objetivo do produto

Criar o **MACH1 Display Controller**, aplicativo Windows 10/11 x64 com:

- C# e **.NET 10 LTS**, WPF e MVVM, código modular, testável e distribuível.
- Leitura real de CPU por **LibreHardwareMonitorLib incorporada**, sem exigir a GUI ou servidor HTTP do LibreHardwareMonitor; usar **NVML** para GPUs NVIDIA e fallback sensato, com identificação persistente por UUID/PCI Bus ID, não por GPU0/GPU1.
- Configuração **independente da barra superior, campo numérico superior e campo numérico inferior**. Perfis CRUD, favoritos, alternância automática por tempo, presets e escolha da unidade °C/°F quando aplicável.
- **Perfil padrão do usuário:** barra = temperatura da CPU; campo superior = temperatura da RTX 3070; campo inferior = temperatura da RTX 3060 Ti. Atualizar ~1 Hz. Avisar visualmente que o cooler mantém **W** aceso no campo inferior mesmo quando o número representa a temperatura da GPU.
- Dashboard com **prévia fiel** do display físico, leituras reais, status do dispositivo, botões ligar/desligar, perfis, sensores, diagnósticos, configurações e visual moderno (dark-first, navegação simples, acessível).
- Ícone na bandeja (tray), minimize-to-tray, single instance, iniciar com Windows (pós-login, opt-in), iniciar minimizado, preferências persistentes versionadas, logs locais, tratamento de suspend/resume e USB desconectado.
- Publicação self-contained `win-x64` e instalador versionado, documentação de instalação, desinstalação e troubleshooting, sem dependência de Python no produto final.

Entregue o **software inteiro**. Não pare depois de escrever apenas o encoder nem depois de desenhar uma UI estática. Implemente todas as camadas offline e funcione com `FakeHidTransport` mesmo que a homologação física exija intervenção posterior do usuário.

## 3. Segurança e restrições ABSOLUTAS

1. Nunca executar automaticamente envio HID real durante `dotnet build`, `dotnet test`, CI, inicialização de desenvolvimento, onboarding ou sem consentimento explícito do usuário.
2. Iniciar em modo **Simulação**. Ativar hardware real exige etapa consciente e confirmação adequada. Não instalar serviço/tarefa elevada sem aprovação.
3. O encoder real deve aceitar **somente** relatórios tipados do protocolo já conhecido; sem payload arbitrário pela UI/IPC, sem fuzzing, sem atualização de firmware, sem comandos especiais `07 FD`, nem mensagens tipo 3 `07 00`…`07 04` no PID `4D84`.
4. Selecionar exclusivamente VID/PID **e** interface/usage/collection corretas; interromper se encontrar zero ou múltiplos candidatos.
5. Nunca competir com MACH1 DIG: detectar conflito conhecido e pedir fechamento, sem matar processo automaticamente.
6. Fila serializada, fluxo normal **no máximo 1 envio por segundo**; ao primeiro erro HID grave, especialmente `0x1F`, **parar, liberar handle e bloquear envios subsequentes** até ação manual. Sem tentativas infinitas de reconexão.
7. Modo seguro para barra por padrão: somente faixa de níveis capturados `0x30/0x40/0x50` (ou equivalente °F observado/validado), com saturação bem explicada na UI. Suporte acima disso (`0x60` até `0x90`) é **experimental**, separado e desligado por padrão; só implementar como configuração avançada com consentimento explícito, sem ativação automática até validação real.
8. Valores inválidos ou sensores ausentes/stale não viram números falsos; bloquear frame daquele perfil. Nunca enviar zeros como substituto, porque `07` + zeros pode apagar o painel.
9. Não desabilitar driver, mexer em BIOS, curvas de fan, RGB, WinUSB ou firmware. Não executar binários proprietários de `references`.
10. Privilégios: preferir **UI normal + pequeno helper HID elevado** com canal local seguro e comando validado. Se isso não for viável com implantação correta, usar fallback documentado/consentido sem elevação silenciosa, mantendo separação no código.

## 4. Especificação de arquitetura

Projete solução multi-projeto quando útil:

- `Mach1.Core`: domínio (`SensorReading`, `DisplayFrame`, mapeamentos e encoder), sem referência a UI/HID.
- `Mach1.Sensors`: LHM + NVML + catálogo e identidades estáveis; injetável para testes.
- `Mach1.Hid`: descoberta da coleção HID, capabilities, transporte Win32 e fake.
- `Mach1.Application`: scheduler, perfil, estado, configuração, logs e orquestração.
- `Mach1.Desktop`: WPF/MVVM, componentes, tray, páginas, prévia e onboarding.
- `Mach1.HidHost`: helper elevado e Named Pipe seguro apenas se justificado e corretamente implementado.
- `tests/*`: testes unitários, integrações com fakes e validações de UI não-HID.

Não acople a thread WPF a consultas de sensor ou transferência USB. Use cancelamento, controle de erros, IDisposable, single instance e shutdown correto. Não introduzir UI em Chromium/Electron; é um utilitário Windows nativo.

## 5. Funcionalidades e fluxos obrigatórios

### Dashboard

Mostrar CPU e GPUs, perfil ativo, prévia dos 3 campos, nível de barra, ligação/estado do display, last successful send, estado do hardware e avisos quando uma unidade física não corresponde à métrica configurada.

### Perfis

Presets CPU, RTX 3070, RTX 3060 Ti, misto e rotação; CRUD completo de perfis, intervalos, ordem, liga/desliga, editar sem disparar hardware, prévia em tempo real simulada, configuração avançada de barra com proteção.

### Sensores

Lista real das métricas de CPU e de todas as GPUs, nomes, fontes, UUID/PCI IDs quando disponíveis, unidades, timestamp, possibilidade de vincular/revincular o sensor; lidar com alteração da ordem NVML.

### Configurações

Inicializar no login, iniciar minimizado, tray, intervalo (mínimo 1 s de envio HID normal), preferências °C/°F, política de encerramento, logs, export/import de config com esquema e validações, diagnóstico de permissões e conflitos.

### Diagnóstico

Dispositivo-alvo encontrado/ausente, HID capabilities, admin state, sensores, erros, modo fake e **um único pacote pré-validado somente após confirmação explícita**. Não adicionar console com comandos USB livres.

### Empacotamento

Produzir scripts de build, testes, publish win-x64, instalador e documentação, com revisão de licenças e compatibilidades das dependências.

## 6. Plano de execução: implementar tudo em etapas

Siga `docs/07_DELIVERY_PLAN.md` integralmente:

1. Faça inventário de `references/`, reconcilie com os docs, crie solution e arquitetura.
2. Implemente encoder e FakeHidTransport com testes dos pacotes reais.
3. Integre sensores LHM/NVML, IDs estáveis, perfis, persistência e scheduler.
4. Implemente toda a interface WPF (não somente mockups), tray, onboarding e telas de configuração.
5. Implemente HID Win32 e/ou helper de menor privilégio, com proteção de falhas, sem enviar comandos ao hardware durante o desenvolvimento.
6. Faça publish/instalador, documentação de operação e checklist de homologação.

**Continue autonomamente nas etapas seguras** quando um marco estiver passando. Faça escolhas técnicas sensatas e documente-as; não peça autorização para cada detalhe de UX ou biblioteca. Peça confirmação só quando uma ação real mexer em hardware, permissões, tarefas de logon ou outras alterações externas significativas.

## 7. Critérios de qualidade e aceite

- Unit tests de cada posição do pacote, exemplos `036/004`, `039/050`, `095°F/002`, OFF; conversão °C/°F e política segura da barra.
- Integração fake de sensor -> perfil -> frame -> encoder -> fila -> fake transport; testar sensor indisponível, GPU reordenada, múltiplas instâncias e falhas HID.
- Evidenciar `dotnet build`, `dotnet test`, `dotnet publish` com resultados reais. Corrigir erros; **não declarar teste executado se ambiente não suportar Windows/WPF**.
- Sem relatórios USB enviados por CI, install ou testes automáticos. A homologação física fica documentada e só ocorre em execução manual do usuário.
- Código com logs locais, tratamento de exceções, README, scripts reproduzíveis e commits pequenos se Git estiver disponível.
- UI com estados e limitações honestas: não prometer alteração de ícones, letras ou imagens.
- Versões NuGet fixadas e licenças/avisos revisados antes de redistribuição (LHM, NVML, frameworks de UI, instalador).
- Produto não deve precisar do processo original MACH1 DIG nem do Python/servidor HTTP para operar.

## 8. Saída que quero de você (Codex)

**No início**: descreva brevemente o inventário de `references/`, plano e escolhas de tecnologias específicas. **Em seguida, execute o trabalho no repositório**, criando e editando os arquivos reais.

**Em cada marco**: informe o que foi implementado, resultados dos comandos de build/test, limitações reais e próximo passo, mas não pare indefinidamente se puder continuar trabalho seguro.

**Ao final**: entregue solução compilável, projeto WPF completo, testes, instalador/publicação, documentação e `docs/HARDWARE_VALIDATION_CHECKLIST.md`. Informe exatamente o que foi comprovado por testes automatizados e o que ainda precisa ser validado no cooler físico. Se o ambiente de desenvolvimento não permitir compilar WPF, finalize arquivos e scripts de build mesmo assim, sinalizando essa limitação sem inventar resultados.

**Comece agora.**
