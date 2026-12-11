# Segurança e validação

Testes usam apenas FakeHidTransport e sensores simulados. Encoder byte a byte,
conversão, extremos, barra, tipos, validade e idade; GPU reordenada e ambígua;
perfis, JSON, migração, corrupção; fila >= 1 s, cancelamento e latch de erro;
seleção HID estrita e rejeição de 65 bytes. UI smoke usa modo --smoke-test,
que não carrega LHM/NVML nem descobre HID.

Build, testes, publicação e instalador nunca enviam HID ou registram login.
Nenhum original em reference/ é executado pelo produto. Relatórios de execução
reais ficam em VALIDATION_RESULTS.md. Hardware depende de checklist separado.
