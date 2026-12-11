# Correção 1.0.1 — interface e caminho até o visor

## Diagnóstico observado em 11/12/2026

As capturas do usuário e a inspeção somente leitura da configuração/logs locais
mostraram condições distintas, que a interface anterior não separava bem:

1. HID permanecia no fake: “SIMULAÇÃO · sem USB”. Uma prévia numérica podia
   coexistir com sensores reais, sem representar um envio ao cooler.
2. O perfil misto salvo usava potência da CPU na barra e a mesma identidade de
   GPU nos dois campos. Os demais perfis ainda tinham vínculos sim: de exemplo.
3. A CPU era enumerada, mas as temperaturas não tinham valor nas capturas.
4. Texto claro em listas/popup brancos tornava as seleções quase ilegíveis.

Os logs disponíveis tinham início em simulação e ativação de sensores reais;
não havia evento de habilitação ou envio HID. Isso não testa o protocolo físico.
Não foram copiadas identidades GPU ou caminhos pessoais para este documento.

Consulta de metadados do Windows confirmou PawnIO cadastrado e em execução;
a sessão de diagnóstico estava sem elevação. A causa da temperatura ausente
não foi confirmada por uma execução elevada. O INF upstream de PawnIO usa
acesso padrão para SYSTEM/administradores; isso torna restrição de acesso uma
hipótese relevante, sem provar a ACL efetiva deste PC:
[INF oficial](https://github.com/namazso/PawnIO/blob/master/PawnIO/PawnIO.inf.in).
A LHM 0.9.6 abre o dispositivo existente e usa módulos PawnIO para Intel:
[PawnIo.cs da versão usada](https://github.com/LibreHardwareMonitor/LibreHardwareMonitor/blob/v0.9.6/LibreHardwareMonitorLib/PawnIo/PawnIo.cs).

Uma consulta NVIDIA-SMI somente leitura confirmou as duas GPUs presentes,
RTX 3070 e RTX 3060 Ti, com temperatura disponível naquele momento. Isso não
equivale a homologar a integração C# ou transmitir esses dados ao cooler.

## Correções implementadas

- Tema completo para seletores, lista de perfis, tabela, popup e rolagem;
  navegação lateral, cartões de métricas e ações de salvar fixas no editor.
- Estado dos sensores separado de estado USB: exemplos, leituras reais e
  autorização/bloqueio do envio não são mais apresentados como um único modo.
- Etapas visíveis na Visão geral: ler sensores, configurar perfil, confirmar
  teste único ou envio contínuo. Botões reais bloqueados quando faltam leituras.
- Modelos de preenchimento por perfil: misto, CPU, RTX 3070 e RTX 3060 Ti.
  Apenas editam campos; “Salvar e usar” é explícito e não habilita USB.
- Unidades °C/W/% nos seletores, temperaturas antes de potência/utilização;
  alerta de número superior/inferior usando o mesmo sensor.
- Erros identificam o campo (barra/superior/inferior), sensor e falta de leitura,
  vínculo demonstrativo, ausência ou ambiguidade. Sem substituição por zero.
- Preferência CPU Package → Tctl → Core Max → Core Average, com empates e
  múltiplas CPUs bloqueados. Uma GPU da LHM nunca é selecionada como CPU.
- Trocar a fonte atualiza imediatamente o catálogo e preserva rascunhos;
  linhas de sensores mantêm identidade para não reiniciar a seleção/rolagem.
- Diagnóstico da CPU consulta somente metadados de serviço/permissão; não
  instala/inicia driver, não altera ACL nem eleva o processo.
- Scripts usam a versão do projeto para produzir artefatos 1.0.1 e preservar
  os instaladores 1.0.0 existentes.

## Uso após atualizar

1. Fechar a versão antiga pelo menu Sair. Abrir a versão **1.0.1**, indicada
   sob a marca MACH1. A configuração pessoal é preservada.
2. **Ler sensores reais** e confirmar somente essa leitura.
3. Em **Perfis**, escolher um modelo e pressionar **Preencher vínculos**.
   Conferir barra, número superior e inferior; **Salvar e usar perfil**.
4. Se CPU continuar sem valor, usar temporariamente um modelo GPU. O perfil
   misto com barra CPU continua bloqueado corretamente enquanto faltar leitura.
5. Fechar MACH1 DIG e confirmar manualmente **Teste único real**. Só autorizar
   envio contínuo após observar o resultado físico. A 1.0.1 não muda o encoder,
   capacidades aceitas, intervalo mínimo, lista HID ou latch de falhas.

O agente não alterou a configuração pessoal nem enviou HID. Não houve
elevação, reinstalação de drivers, alteração de ACL, tarefas ou início no login.

## Teste físico posterior autorizado pelo usuário

Após autorização explícita na conversa, foi feita uma única transmissão em
11/12/2026, sem elevação. Verificação prévia: uma coleção 1A2C:4D84,
FF01/0001, 64 bytes, ID 07; nenhum conflito conhecido. NVIDIA-SMI forneceu
43,2 °C para RTX 3070 e 34,8 °C para RTX 3060 Ti; frame tipado com barra
segura 0x40 e números arredondados 043/035. `HidD_SetFeature` retornou sucesso.
A confirmação visual e a atualização contínua ainda não foram verificadas.
O teste não alterou configurações, permissões, drivers ou tarefas.
