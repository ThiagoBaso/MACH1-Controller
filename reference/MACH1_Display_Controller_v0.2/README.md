# MACH1 Display Controller — protótipo 0.2 (diagnóstico HID)

Software experimental para o **MACH1 Echo Digital P50i DIG**, validado no Windows com dispositivo HID `1A2C:4D84`, coleção `FF01/Col07` e Feature Report `0x07` de 64 bytes.

## Instalação (Windows, Python 3.14)

1. Feche o **MACH1 DIG** completamente (inclusive o ícone na bandeja do Windows).
2. Abra um terminal na pasta do projeto e instale:

   ```powershell
   py -3.14 -m pip install hidapi nvidia-ml-py
   ```

3. Para monitorar **CPU**, instale e execute o **LibreHardwareMonitor** a partir de seu [repositório oficial](https://github.com/LibreHardwareMonitor/LibreHardwareMonitor/releases), preferencialmente como administrador quando necessário para os sensores da CPU. Ative a opção **Options > Remote Web Server** (a localização exata do menu pode variar com a versão). Confira no navegador:

   `http://127.0.0.1:8085/data.json`

   **Segurança:** use o servidor somente quando necessário e não disponibilize a porta 8085 na rede local/internet. Dependendo da versão, o servidor pode escutar em todas as interfaces; verifique o firewall. Não desative as proteções do Windows para fazê-lo funcionar.

## Comandos

   ```powershell
   # Primeiro, sem transmissão USB: confirma sensores CPU
   py -3.14 mach1_monitor.py --list-cpu

   # GPUs disponíveis (índices NVML; não assuma a ordem)
   py -3.14 mach1_monitor.py --list-gpus

   # Teste de leitura sem qualquer escrita no display
   py -3.14 mach1_monitor.py --mode cpu --dry-run --once

   # Monitor CPU continuamente (°C e watts)
   py -3.14 mach1_monitor.py --mode cpu

   # Monitor GPU por índice, usando somente NVML
   py -3.14 mach1_monitor.py --mode gpu0
   py -3.14 mach1_monitor.py --mode gpu1

   # Alternar CPU, GPU0, GPU1 a cada 5 segundos
   py -3.14 mach1_monitor.py --mode cycle --cycle-seconds 5

   # Alternar só duas GPUs, sem precisar do LibreHardwareMonitor
   py -3.14 mach1_monitor.py --mode cycle --cycle-sources gpu0,gpu1
   ```

Pressione **Ctrl+C** para encerrar. O programa libera a interface HID ao sair. Não altera firmware, drivers, tensão nem controle do ventilador.

## Diagnóstico de falha HID (`-1/64`)

A versão 0.2 preserva o protocolo validado e inclui o texto retornado por `hid.error()`. **Encerra imediatamente ao falhar a transmissão**, em vez de gerar avisos infinitos. Para distinguir um problema de acesso ao dispositivo de um problema do loop:

1. Feche completamente o MACH1 DIG (Gerenciador de Tarefas e ícone da bandeja).
2. Confirme que o teste conhecido continua funcionando, se você ainda tiver `mach1_display_custom.py`:
   `py -3.14 mach1_display_custom.py --temp 42 --watts 15`
3. Execute o envio único da versão nova:

   ```powershell
   py -3.14 mach1_monitor.py --mode gpu0 --once
   ```

4. Se retornar `-1/64`, experimente a abertura/fechamento por envio (como no script personalizado):

   ```powershell
   py -3.14 mach1_monitor.py --mode gpu0 --once --reopen-each-send
   ```

5. Somente se esse segundo teste funcionar, execute o monitoramento contínuo:

   ```powershell
   py -3.14 mach1_monitor.py --mode cycle --cycle-sources gpu0,gpu1 --cycle-seconds 5 --reopen-each-send
   ```

Não tente enviar comandos desconhecidos a outras interfaces nem altere drivers para contornar erros HID. Se ambos os modos falharem, registre a mensagem `Detalhe:` para investigar a causa. A opção `--reopen-each-send` é experimental e pode não resolver a falha.

## Funcionamento / limites

- Campo superior: **temperatura em °C**. Campo inferior: **potência em W**.
- A segunda leitura é potência elétrica, **não uso da CPU em %**.
- Valores são **reais** quando os sensores respondem; não há valores simulados nem substituição por zero quando falta sensor.
- O display tem três dígitos por campo. Valores de 100 a 999 são codificados como três algarismos, porém **isso ainda precisa ser validado em teste prático** no seu display; a validação anterior cobriu números menores que 100.
- A alternância troca os *números*; os símbolos impressos/iluminados `°C` e `W` continuam os mesmos.
- Ao fechar, o último valor pode permanecer visível ou apagar, dependendo do firmware. **Não interpretar o último valor como leitura atual** após o encerramento.
- O programa não altera a velocidade da ventoinha nem interfere no resfriamento da CPU.
- O modo CPU depende do LibreHardwareMonitor servindo dados localmente; **GPU0/GPU1** dependem de NVML/NVIDIA. A ordem GPU0/GPU1 deve ser conferida com `--list-gpus`.
- Se a leitura falhar durante a execução, o programa registra o erro e **não transmite um valor inventado**. Interrompa em caso de leituras repetidamente indisponíveis.

## Caso os sensores da CPU tenham nomes diferentes

Liste com `--list-cpu` e selecione manualmente por trecho do caminho:

```powershell
py -3.14 mach1_monitor.py --mode cpu --cpu-temp-match "CPU Package" --cpu-power-match "CPU Package"
```

## Testes locais sem dispositivo

```powershell
py -3.14 -m unittest -v test_mach1_monitor.py
```

O pacote foi verificado estaticamente e com testes em ambiente de desenvolvimento; **o loop de telemetria contínua ainda deve ser validado no seu Windows**.
