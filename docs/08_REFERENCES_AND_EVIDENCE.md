# Referências e grau de confiança

O material analisado foi mantido localmente em `reference/`, não `references/`,
e não é distribuído no repositório. Preserve a cópia local sem renomear.
Inventário SHA-256 separado em REFERENCE_INVENTORY.csv.

Confiança maior: testes físicos relatados pelo usuário no prompt/AGENTS:
036/004 funcionou, barra 30→40 mudou quatro→cinco blocos, C/F alterou ícone,
envio e GPU cycle funcionaram elevados; erro 1F e recuperação por desligamento.
São relatos, não testes repetidos nesta implementação.

Confiança intermediária: CSVs derivados `mach1_hid_reports.csv` e
`relatorios_stress_30a54.csv` (39 relatórios neste último), protótipos e testes
Python. Estes não equivalem à captura original. Correlacionam 30/40/50 com
faixas de temperatura. Não comprovam visualmente 50, centenas ou outras funções.

Ausentes: README raiz, docs originais 01–09, capturas pcap/pcapng, relatórios
separados de engenharia reversa, DeviceDriver.exe, firmware e descritor bruto.
Não inventar conteúdo ou evidência destes arquivos. README dos protótipos
referencia capturas que não vieram neste checkout.

Divergências: cgpu.py permite até 90 embora sua descrição prometa 50;
versões antigas aceitam intervalo 0,5 s e identidade GPU por índice.
A implementação C# aplica as regras mais restritas do prompt mestre.
