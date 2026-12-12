# Inicialização e reconexão — 1.1.3

O usuário autorizou substituir o bloqueio permanente por reconexão automática,
mantendo a arquitetura de UI normal e leitor de CPU elevado separado.
Essa decisão substitui a política anterior de recuperação exclusivamente manual.

- CpuReader é WinExe: a tarefa sob demanda não abre console.
- O detector de conflito exclui o próprio Mach1.CpuReader; antes ele era confundido com MACH1 DIG.
- A janela aparece após carregar preferências, antes da inicialização dos sensores.
- Falhas de conexão aguardam 2, 5, 10 e depois 30 segundos entre tentativas.
- Descoberta validada e ausência de chamada nativa pendente são exigidas antes de reconectar.
- O comando falho não é reproduzido; o próximo envio é reconstruído com leituras atuais.
- O bloqueio hid-fault.lock legado é removido após conexão validada e não é recriado.
- Simulação, pausa/OFF, modo offline e configuração inválida não iniciam reconexão.
- Logs locais incluem mensagem, HRESULT, código nativo e exceções internas/stack trace.
- Uma notificação na bandeja informa a falha; detalhes permanecem na interface.

Validação automatizada usa somente sensores/transporte simulados.
Reconexão após desligamento USB físico e reinício do Windows precisam de validação no computador do usuário.

Em 12/12/2026 foi confirmado que o leitor em Program Files ainda era 1.1.2
com subsistema de console, enquanto o pacote instalado continha o leitor 1.1.3
WinExe. A atualização anterior falhou porque o Agendador devolveu o nome da
conta em vez do SID; o atualizador agora resolve o nome para SID antes de
comparar. O lançador fecha ao concluir com sucesso e mantém erros visíveis.
O novo script foi copiado à instalação local; a substituição protegida e a
ausência de janela ainda dependem da execução e confirmação UAC pelo usuário.
`scripts/Build.ps1 -SkipRestore`: 84 testes aprovados; aviso NU1900 por
indisponibilidade da consulta de vulnerabilidades do NuGet.

Na tentativa seguinte, o atualizador informou "Manifesto incompleto": no
Windows PowerShell 5.1, o uso de `@()` sobre a saída de `ConvertFrom-Json`
aninhava o array. A leitura foi corrigida e os 213 arquivos do pacote instalado
foram conferidos por SHA-256. A atualização protegida ainda requer nova
execução pelo usuário e validação do resultado.

Na nova execução, o usuário confirmou o fechamento da janela e o resultado
registrou sucesso com oito arquivos atualizados. Conferência local confirmou
leitor 1.1.3, subsistema Windows GUI (2), e tarefa registrada em estado Pronto.
A abertura posterior do aplicativo e o visor físico não foram testados nesta etapa.
