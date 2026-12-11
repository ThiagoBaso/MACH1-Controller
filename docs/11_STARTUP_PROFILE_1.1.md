# Alterações 1.1.0

O usuário autorizou iniciar normalmente com sensores reais e perfil salvo,
substituindo a instrução anterior de reiniciar sempre em simulação. Testes,
CI, smoke e instalador não inicializam hardware nem transmitem relatórios.
Na abertura normal, descoberta e capacidades são conferidas antes de criar
transporte; o primeiro envio somente ocorre com sensores válidos, identidade
única, sem MACH1 DIG e no mínimo um segundo entre envios. Ocorre uma tentativa
de abertura e não há loop automático de recuperação após falha de transmissão.
Erro fatal persiste em `hid-fault.lock` e exige ação manual de recuperação.
Arquivos de configuração inválidos não habilitam o transporte real.

Cada campo tem dois seletores: tipo (temperatura, potência ou uso) e dispositivo.
Selecionar por nome resolve uma única identidade do catálogo, persistida no
perfil por ID estável LHM/NVML; múltiplos sensores para a mesma combinação são
tratados como ambíguos. Reordenação de GPUs não altera IDs salvos.

O acesso ao PawnIO exige UAC neste computador: não se pode reaproveitar a
aprovação de um processo elevado depois de encerrado sem um serviço/tarefa
privilegiada. O app solicita o UAC do Windows ao precisar de CPU; se recusado,
CPU fica indisponível e perfis dependentes não são enviados. A UI continua sem
elevação e o auxiliar tem apenas leitura de CPU. Nenhum mecanismo para suprimir
o UAC, serviço, driver ou tarefa é instalado automaticamente.

O início com Windows fica pronto na aba Configurações, usando Run do usuário
somente quando o usuário clicar Aplicar e confirmar. Essa opção não foi ativada
nem testada nesta máquina durante o desenvolvimento. A aba Diagnóstico e os
botões de teste foram removidos; erros permanecem visíveis e recuperação manual
é oferecida se necessária. A confirmação de perfil e os registros locais são
mantidos. O README descreve a operação atual; demais documentos históricos
mantêm referências às versões anteriores para preservar resultados de teste.

A revisão `.gitignore` exclui SDK/pacotes locais, builds, artefatos, logs,
backups, `.env` e caches. Os 16 arquivos em `reference/` já estão rastreados
no Git e continuam no repositório: revise direitos e conteúdo antes de torná-lo
público. `.gitignore` não remove arquivos já rastreados do histórico.
