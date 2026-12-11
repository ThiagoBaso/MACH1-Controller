# MACH1 Display Controller — v0.3 (barra em investigação)

Versão experimental do controlador para o MACH1 Echo Digital P50i DIG. Preserva as funções de monitoramento CPU/GPU da v0.2 e corrige um byte que permanecia fixo nos relatórios enviados ao painel.

## Descoberta da captura de estresse

Na captura `stress_cpu_30a50graus.pcapng`, o aplicativo original enviou **39 relatórios HID Feature de 64 bytes**, todos com status USB bem-sucedido, com temperaturas de **33 até 54 °C**.

O **quinto byte (índice 4)** variou exatamente com a faixa decimal da temperatura:

- 33–39 °C: `0x30`
- 40–49 °C: `0x40`
- 50–54 °C: `0x50`

**Hipótese, ainda não demonstrada visualmente:** o quinto byte controla os blocos da barra superior ou participa do formato de representação da temperatura. Em v0.1/v0.2 o byte ficava sempre em `0x30` e a barra não acompanhava os valores personalizados de temperatura.

### Limitação de segurança

O modo padrão `--bar-mode observed` utiliza **somente os três bytes observados** nos pacotes do fabricante. Abaixo de 30 °C limita a `0x30`; acima de 59 °C limita a `0x50`. Assim, o valor numérico continua correto, mas a barra pode ficar limitada. Não transmitimos `0x60`, `0x70`, `0x80` ou `0x90` porque esses valores não apareceram nas capturas. O modo `--bar-mode legacy` preserva o `0x30` da v0.2 para comparação.

## Uso

Windows com Python 3.14:

```powershell
py -3.14 -m pip install hidapi nvidia-ml-py
```

**Primeiro, sempre sem enviar nada ao USB:**

```powershell
py -3.14 mach1_monitor.py --mode gpu0 --dry-run --once
```

Se estiver tudo correto e desejar testar uma única atualização no painel:

1. Feche completamente o programa original MACH1 DIG, inclusive a bandeja.
2. Abra o PowerShell **como administrador** (foi necessário no PC testado).
3. Execute:

```powershell
py -3.14 mach1_monitor.py --mode gpu0 --once
```

O pacote enviado será mostrado no terminal: temperatura da GPU, watts e quinto byte atualizado quando a temperatura estiver na faixa observada. Se houver erro HID, pare. Não repita tentativas indefinidamente.

**Comparação do modo anterior (opcional, ainda com uma única atualização):**

```powershell
py -3.14 mach1_monitor.py --mode gpu0 --once --bar-mode legacy
```

**Depois de validar os testes de envio único**, alternância contínua entre as duas GPUs:

```powershell
py -3.14 mach1_monitor.py --mode cycle --cycle-sources gpu0,gpu1 --cycle-seconds 5
```

Para monitoramento CPU, configure o LibreHardwareMonitor e seu servidor HTTP local em `http://127.0.0.1:8085/data.json`. Veja os comandos `--help` para modos e opções adicionais.

## Segurança e limites

- Não alteramos firmware nem controle do ventilador.
- O byte da barra está correlacionado à temperatura, mas sua função visual ainda precisa ser comprovada.
- A leitura de GPU é feita pela biblioteca NVIDIA NVML. A segunda linha mostra **potência em W**, não porcentagem de uso.
- Se o dispositivo USB falhar novamente, interrompa os testes. A recuperação anterior exigiu desligamento elétrico completo.
- Evite executar o programa original e o controlador Python simultaneamente.
- Executar como administrador resolveu os testes HID no PC original, mas não está comprovado que a elevação de privilégio seja a única causa do erro anterior.

## Testes sem tocar no hardware

```powershell
py -3.14 -m unittest -v test_mach1_monitor.py
```

