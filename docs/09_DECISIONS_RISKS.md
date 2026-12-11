# Decisões, hipóteses e riscos

- .NET 10, WPF nativo e MVVM sem framework adicional. Dependências fixadas.
- Somente barra segura: extensão experimental não é necessária ao produto e
  não foi exposta. Não há extrapolação contínua acima de 50.
- Aceitar apenas caps=64 é conservador; se o descritor real for 65, o produto
  bloqueará o dispositivo até investigação e teste físico pontual autorizado.
- Acesso HID direto asInvoker é fallback consciente. Não há elevação silenciosa.
  Erro 1F não prova sozinho necessidade de administrador.
- LHM pode precisar de acesso a driver de kernel para CPU. Inicialização é
  opt-in por sessão, com aviso. Nunca a iniciar em build/test/smoke/instalador.
  Leitura CPU sem permissão será indisponível; UI não será elevada automaticamente.
- IDs LHM podem mudar com hardware/BIOS; exigir revinculação explícita.
- NVML fallback é PCI quando UUID indisponível; se ambos faltarem, GPU é rejeitada.
- Intervalo mínimo entre inícios de envio é 1 s usando relógio monotônico.
- Timeout de chamada nativa síncrona não garante cancelamento do driver.
  Bloquear a sessão e impedir recuperação enquanto chamada estiver pendente.
- Último valor físico pode permanecer após perda de sensores, desconexão ou saída.
  UI mostra estado inválido e não finge que esse valor é atual.
- Instalador por usuário sem assinatura digital nesta entrega; não instala drivers.
- A homologação física, elevação alternativa e assinatura são pendências explícitas.
- 1.0.1: serviço PawnIO presente/em execução não comprova acesso da aplicação.
  CPU sem temperatura continua bloqueando o misto. A hipótese de permissão é
  informada sem reinstalar driver ou elevar. Perfis GPU permanecem independentes.
- 1.0.1: o modo de leitura e a autorização USB são estados separados. A prévia
  com sensores reais não é chamada de envio ao cooler. Consultar docs/10 para
  os problemas observados na configuração e no contraste da interface anterior.
- 1.0.2: CPU Package foi lida com sucesso em processo elevado após autorização
  explícita do usuário. Um auxiliar de CPU com UAC sob ação explícita transmite
  uma leitura tipada por named pipe com ACL de usuário atual, nome aleatório,
  PID do cliente/servidor conferidos, mensagens limitadas e expiração. A UI
  segue sem elevação; o auxiliar não implementa comandos ou transporte HID.
  Sem leitura, com ID divergente ou mensagem antiga, o perfil permanece bloqueado.
  O ciclo completo com UAC no produto ainda depende de validação pelo usuário;
  somente o diagnóstico elevado pontual e o IPC com sensores fake foram testados.
