# Perfis repetidos e tarefa opcional — 1.1.1

O usuário autorizou uma tarefa privilegiada para evitar UAC repetido. Os testes
automatizados demonstram que o mesmo sensor pode ocupar barra, campo superior
e inferior, reproduzindo frame e persistência por fake, sem transmissão HID.
A prévia deixou de tratar números iguais como alerta. A configuração anterior
continha presets vinculados a IDs `sim:`; agora somente esses IDs históricos
conhecidos são substituídos por correspondência real única ao iniciar. IDs reais
já escolhidos são preservados, e sensores ambíguos não são substituídos. Isso
corrige uma causa concreta de perfis antigos sem vínculo; a mensagem exata vista
pelo usuário ao tentar usar campos iguais não ficou registrada nos logs.

O leitor `Mach1.CpuReader` é um projeto separado, CPU-only, sem referência ao
projeto HID. Sua entrada não aceita argumentos ou comandos, e apenas escreve
uma temperatura geral LHM válida em pipe local limitado por ACL ao usuário;
conexões remotas são rejeitadas. O cliente verifica o processo servidor antes
de ler. Não usa `CurrentUserOnly` para exigir a mesma elevação nos dois lados.
A instalação
opcional valida hashes dos arquivos empacotados, copia para Program Files com
ACL de leitura para usuários e escrita apenas para SYSTEM/Administradores e
cria tarefa sob demanda com uma única ação fixa, token interativo, privilégios
altos e nenhuma senha armazenada. Não há disparador automático de login.

Antes de iniciar a tarefa, a UI verifica XML, SID, ação fixa sem argumentos,
diretório de trabalho, ausência de gatilhos e proteção DACL/owner da tarefa e
dos arquivos instalados. Após conectar, verifica o caminho do processo servidor.
Mensagens têm tamanho limitado e idade validada. Mesmo
com tarefa, a UI permanece sem elevação e só aceita leitura de CPU se o ID
coincidir com o catálogo local. A tarefa não pode enviar comandos ao display.
O manifesto SHA-256 detecta corrupção; ele não é uma assinatura digital e não
garante autenticidade se o pacote inteiro for alterado. O MSI não é assinado.

Em 11/12/2026 a instalação foi iniciada após autorização do usuário, mas o UAC
não apareceu para ele e o Windows retornou cancelamento. Não foi criada pasta
em Program Files nem tarefa. A configuração opcional foi incluída no pacote
para ser aberta diretamente na sessão do usuário. O caminho completo
tarefa → pipe → leitura CPU real ainda não foi testado; o app conserva fallback
via UAC se a tarefa não existir ou não atender à política de verificação.

Os 73 testes automatizados e smoke WPF usam apenas transporte e sensores
simulados; não instalam tarefa nem enviam comandos HID. A homologação física
de perfis com valores iguais ainda depende da execução da nova versão pelo usuário.
