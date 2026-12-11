# Protocolo permitido

VID 1A2C, PID 4D84, MI_01, Col07, usage page FF01, usage 0001.
Feature ID 07. Frame lógico: 64 bytes, ID em 0, dígitos decimais numéricos
em 1–3 e 5–7, barra/unidade em 4, zeros em 8–63. OFF: 07 e 63 zeros.
Exemplo: 07 00 03 06 30 00 00 04 e 56 zeros. Unidade Fahrenheit soma 1
ao byte de barra; os números de temperatura são convertidos separadamente.

Barra normal limitada a 30/40/50 hex. Arredondamento half-up antes de selecionar
a dezena. Não há suporte experimental acima de 50 nesta versão.
Não existem comandos para letras, imagens, firmware, fan ou ícones livres.

Comprimento nativo deve ser consultado em HIDP_CAPS.FeatureReportByteLength,
que inclui Report ID. Nesta versão apenas capabilities de 64 bytes e ID 07
validado por HidP_InitializeReportForID são aceitas. 65 é rejeitado, sem padding
ou tentativa alternativa. A discrepância do binário (ausente) aguarda homologação.

Fontes de API: [Microsoft HIDP_CAPS](https://learn.microsoft.com/en-us/windows-hardware/drivers/ddi/hidpi/ns-hidpi-_hidp_caps),
[HidD_SetFeature](https://learn.microsoft.com/en-us/windows-hardware/drivers/ddi/hidsdi/nf-hidsdi-hidd_setfeature).
