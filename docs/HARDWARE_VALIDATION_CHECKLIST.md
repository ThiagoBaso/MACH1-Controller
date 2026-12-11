# Homologação física — somente pelo usuário

Nenhum item desta lista foi executado automaticamente. Build, testes, smoke,
publish e instalação operam sem envio HID. Não executar os protótipos de probe,
apagamento parcial ou diagnóstico legado: podem usar comandos não permitidos.

- [ ] Instalar/extrair a versão x64 em Windows 10/11 e abrir sem elevação.
- [ ] Confirmar Dados de exemplo e USB desativado no topo; CPU/GPUs são demonstrativas.
- [ ] Fechar MACH1 DIG manualmente, inclusive bandeja; confirmar ausência de conflito.
- [ ] Em Sensores, consentir leitura CPU/GPU. Verificar se a LHM pode ser usada
      com as permissões atuais; não aceitar instalação/elevação não compreendida.
- [ ] Se CPU Package estiver sem leitura, clicar Autorizar leitura da CPU (UAC),
      aceitar explicitamente a elevação do auxiliar e conferir temperatura geral.
      Verificar que a janela principal permanece sem elevação e que o auxiliar
      encerra ao sair ou voltar aos dados de exemplo.
- [ ] Conferir CPU package e UUID/PCI das RTX 3070 e RTX 3060 Ti. Gerar presets
      para sensores atuais ou revincular os três campos manualmente.
- [ ] Conferir perfil misto: barra CPU, superior RTX 3070, inferior RTX 3060 Ti.
- [ ] Diagnóstico → Consultar HID (somente consulta): VID/PID, MI_01/Col07,
      FF01/0001, FeatureLength=64, ID07. Se 65, parar e guardar o resultado;
      não adaptar bytes nem experimentar outro comprimento.
- [ ] Confirmar manualmente UM envio real. Conferir números contra as leituras,
      último envio e pausa após um pacote. Nenhum loop deve iniciar nessa ação.
- [ ] Conferir °C/°F e posição dos ícones, W fixo no campo inferior, quatro/cinco
      blocos em 30/40 e comportamento visual do nível 50 (capturado, não homologado).
- [ ] Se necessário, confirmar OFF real e verificar apagamento completo.
- [ ] Somente após validar envio único, consentir operação contínua ≥1 s.
- [ ] Conferir perfis CPU, GPUs, misto, favoritos, ordem e alternância por duração.
- [ ] Revincular GPU por identidade e conferir após alteração de ordem NVML.
- [ ] Verificar ausência de sensor: prévia fica indisponível; nenhum zero substituto.
- [ ] USB desconectado/erro: transmissão bloqueia, não reconecta em loop e OFF
      também permanece bloqueado. Reconectar não remove o latch.
- [ ] Em erro 0x1F, interromper; guardar relatório sem identidade. Não insistir
      nem elevar a UI automaticamente. Avaliar permissões e estado elétrico com calma.
- [ ] Recuperação manual retorna a simulação pausada; reativação exige novo consentimento.
- [ ] Suspender/retomar Windows revoga hardware e pausa. Usuário precisa reativar.
- [ ] Conferir bandeja, segunda instância traz a janela existente e menu Sair encerra.
- [ ] Opt-in de início pós-login: aplicar somente se desejado; verificar nova
      sessão sempre em simulação. Não há inicialização real autônoma persistida.
- [ ] Validar instalador, upgrade e desinstalação em VM Windows antes de distribuição.
- [ ] Validar teclado, leitor de tela, escala 125/150/200% e alto contraste em Windows.

Registrar versão, versão do Windows/driver, resultados visuais e erro exato.
Nunca registrar capturas USB brutas ou caminhos pessoais no relatório compartilhado.
Centenas codificam corretamente em testes, mas a representação física >99 ainda
exige validação. Não se oferece extensão experimental de barra acima de 0x50.
