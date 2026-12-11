# AGENTS.md — instruções permanentes do MACH1 Display Controller

## Papel do agente

Você está desenvolvendo um produto Windows real que **substitui** o software original MACH1 DIG para o air cooler MACH1 Echo Digital P50i DIG. Leia `README.md`, `CODEX_MASTER_PROMPT.md` e **todos** os arquivos de `docs/` antes de alterar código. Inventarie também `references/` (a pasta já existe; não mova, sobrescreva ou modifique os arquivos originais). Documentos de `docs/08_REFERENCES_AND_EVIDENCE.md` especificam o grau de confiança das fontes.

## Stack e objetivos não negociáveis

- C#, .NET 10 LTS, WPF, MVVM, Windows x64; solução multi-projeto com domínio, sensores, HID, aplicação, WPF e testes isoláveis.
- Modos independentes de seleção de métricas e perfis salvos; modo de alternância; bandeja, início com Windows, opção de iniciar minimizado.
- Leitura direta da CPU via LibreHardwareMonitorLib e duas GPUs NVIDIA (RTX 3070 e RTX 3060 Ti), mapeadas por identidade estável — **não** por índice de enumeração persistido.
- Interface e sensores desacoplados do HID; dispositivo indisponível não pode congelar UI.
- Registro de logs técnicos locais, estados explicativos e configuração versionada/migrável.
- Realizar o produto completo em incrementos e validar offline tudo que for possível; não parar após apenas um protótipo da interface ou do protocolo.

## Regras de segurança do hardware

1. **Qualquer execução com HID real deve estar desabilitada por padrão em testes, builds, desenvolvimento e execução inicial.** Requer escolha consciente do usuário. Os testes automatizados usam `FakeHidTransport`.
2. **NÃO** executar `DeviceDriver.exe`, `FirmwareUpdateTool`, atualizar firmware, instalar drivers USB de terceiros, alterar fan curves, executar fuzzing, varrer bytes desconhecidos ou disparar relatórios tipo 3 (`07 00`...`07 04`) no PID `4D84`.
3. Permitir **apenas** o dispositivo validado VID/PID/interface/coleção e Report ID; rejeitar seleção ambígua, caminho desconhecido ou tamanho incompatível. Não inferir dispositivo apenas pelo nome `USB Gaming Keyboard`.
4. Nunca transmitir simultaneamente com o MACH1 DIG; verificar instâncias conhecidas e tratar conflitos de acesso. Não finalizar processos de terceiros automaticamente.
5. Implementar fila serializada de envios com intervalo mínimo 1 s na operação normal, timeout e cancelamento. Não enviar pacotes após erro: **um erro fatal de HID (incluindo `0x1F`) bloqueia novas transmissões até recuperação manual explícita**; não reconectar em loop.
6. O campo de barra além de `0x50` é **experimental**. Manter modo seguro `0x30–0x50` por padrão; se oferecer extensão até `0x90`, colocá-la sob opção avançada desativada por padrão e confirmação visível, com um único envio de teste e limite; não extrapolar automaticamente durante operação contínua sem validação física.
7. Nenhuma rotina de UI deve aceitar payload HID arbitrário. Utilizar apenas encoder tipado com lista explícita de comandos permitidos (atualizar, apagar, Celsius/Fahrenheit).
8. Sensores inválidos, ausentes, não finitos, velhos ou ambíguos devem bloquear atualização daquele perfil, e nunca gerar um relatório com zeros fingindo ser leitura real ou apresentar temperaturas falsas.
9. Diagnósticos de acesso/permissão devem ser claros. Privilégios elevados foram necessários nos testes do usuário; priorize menor privilégio, **não** adicionar elevação silenciosa nem manter UI elevada por conveniência sem justificativa.
10. Não executar testes que enviem comandos HID como parte de `dotnet test`, CI, smoke test automático ou instalador.

## Padrão de engenharia

- Código legível, tipado, interfaces pequenas, injeção de dependências, `async/await`, cancelamento e `IDisposable`/`IAsyncDisposable` quando adequado.
- Não fazer bloqueio da thread WPF; timer e leitura em background sob controle de ciclo de vida.
- Preferir ferramentas oficiais/estáveis; justificar bibliotecas externas e revisar licenças (especialmente LHM/redistribuição).
- Evitar dependência do servidor HTTP do LibreHardwareMonitor no produto final; integrar a biblioteca diretamente.
- Persistir configurações em `%LOCALAPPDATA%/MACH1DisplayController/` ou caminho equivalente por usuário, com gravação atômica, esquema versionado e tratamento de arquivos corrompidos.
- Incluir logs com rotação, sem registrar capturas brutas USB por padrão; proteger identidade do usuário e caminhos locais nos relatórios.
- Implementar todas as telas com acessibilidade básica: foco, teclado, texto legível, alto contraste e indicação clara de conexão.
- Testes unitários para **cada byte** do encoder, arredondamento, Celsius/Fahrenheit, seleção de sensores, validações, política da barra, perfil, persistência, estados de erro; testes de integração simulados com fake.
- Não usar suposições como fatos. Registrar hipóteses em `docs/09_DECISIONS_RISKS.md` e distinguir TODOs de funcionalidades concluídas.

## Fluxo de trabalho

1. Inspecionar fontes e gerar inventário verificável; reconciliar documentos com os artefatos reais.
2. Escrever um plano curto e `dotnet` solution; criar marcos pequenos e commits quando houver autorização/ambiente Git adequado.
3. Construir todas as partes seguras sem depender de confirmação física; usar fakes e previews.
4. Fornecer um **modo diagnóstico com envio único**, executável apenas por ação explícita e com confirmação; **não o executar automaticamente**.
5. Concluir integração, UI, tray, instalação e documentação, mesmo quando a etapa HID real aguardar teste humano. Sinalizar dependências de validação honestamente.
6. Em cada etapa executar build/test, corrigir erros, registrar comandos e resultados e atualizar checklist de aceite.
7. Ao finalizar, entregar fontes, README operacional, instalador/artefato publicável se o ambiente permitir, resultados dos testes e lista concisa de pendências de hardware que precisam de confirmação.

## Referências e precedência

**Testes físicos relatados pelo usuário**: números personalizados e GPU cycle funcionaram com PowerShell administrador; sem admin houve erro `0x1F`; controladora recuperou após desligamento elétrico; barra mudou de quatro para cinco blocos quando quinto byte foi `0x40`; °C/°F alternou com ícones em posições fixas. A simples coincidência de VID/PID ou dados do executável não autoriza inferir funções ocultas.

**Capturas/relatórios** contêm evidência de protocolo e devem ser confrontados com arquivos efetivamente existentes em `references/`; se um item não existir, documentar ausência, não inventar conteúdo.
