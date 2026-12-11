# Checklist de aceite — implementação offline

Atualização 1.1.0: por pedido expresso posterior do usuário, a abertura normal
passou a iniciar sensores e preparar envio HID automaticamente. Itens abaixo
sobre simulação referem-se a versões anteriores ou ao modo offline de testes.
Os testes automáticos continuam usando somente fake. UAC para CPU permanece uma
limitação do Windows, e o login automático continua opt-in por usuário.

- [x] Inventário real dos 16 arquivos, SHA-256 e ausências documentadas.
- [x] Originais preservados; verificação automatizada dos hashes.
- [x] Solução C# .NET 10 com Core, Sensors, Hid, Application, Desktop e testes.
- [x] Encoder tipado, 64 bytes completos, OFF, half-up, C/F e barra segura.
- [x] Reprodução dos 39 pacotes do CSV de estresse.
- [x] Simulação padrão por sessão; nenhum consentimento USB persistido.
- [x] CPU LHM incorporada e NVML UUID/PCI implementados, ativação explícita.
- [x] Bindings independentes, presets CPU/GPUs/misto, CRUD, favoritos e ordenação.
- [x] Alternância temporizada de perfis habilitados e unidade por perfil.
- [x] Validade/idade/tipo/ambiguidade de sensores; bloqueio sem números falsos.
- [x] Configuração atômica, backup, import/export, esquema e migração/corrupção.
- [x] Fila serializada ≥1 s, cancelamento, timeout, latch e recuperação manual.
- [x] Revalidação de sensores após espera na fila.
- [x] Seleção estrita HID, capabilities/ID07, rejeição de 65 e revalidação do handle.
- [x] Detecção de conflitos conhecidos sem matar processos.
- [x] Telas Dashboard, Perfis, Sensores, Configurações e Diagnóstico.
- [x] Prévia da edição sem envio, dados demonstrativos rotulados e ícones explicados.
- [x] Bandeja, single instance, iniciar minimizado e opt-in de login implementados.
- [x] Manifesto asInvoker; nenhum helper/serviço/tarefa elevada instalado.
- [x] Revogação de acesso HID ao suspender/retomar.
- [x] Diagnóstico somente leitura e confirmação distinta para envio único/contínuo/OFF.
- [x] Logs locais rotacionados; exportação diagnóstica sem identidades/caminhos.
- [x] Build Release Windows, testes com fake e smoke WPF executados.
- [x] Publish self-contained x64, ZIP e MSI gerados sem executar instalação.
- [x] Smoke do executável publicado com runtime externo indisponível e inspeção MSI/ZIP somente leitura.
- [x] 1.0.1: seletor aberto/contraste testados; estados de leitura/USB separados;
      CPU ausente reproduzida com fake, sem impedir perfil independente de GPU.
- [x] 1.0.2: leitura CPU pontual elevada autorizada retornou temperatura real;
      filtro de temperatura geral e IPC do auxiliar foram testados com fakes.
- [ ] Validar auxiliar CPU com UAC integrado ao aplicativo publicado.
- [x] Lockfiles, fonte NuGet explícita, licenças e avisos incluídos.
- [x] Scripts reproduzíveis e workflow Windows offline para CI.
- [ ] Homologar HID, sensores físicos e necessidade real de permissões neste PC.
- [ ] Homologar suspensão/desconexão reais, fidelidade visual e centenas no painel.
- [ ] Testar instalação/upgrade/desinstalação e opt-in de login em VM autorizada.
- [ ] Revisar manualmente leitor de tela, teclado, escalas e alto contraste.
- [ ] Assinar artefatos para distribuição pública (certificado não fornecido).

Os itens de integração física e do Windows estão implementados, porém não
foram executados nesta sessão. Ver HARDWARE_VALIDATION_CHECKLIST.md.
Sem repositório Git inicializado no checkout: não foram criados commits.
