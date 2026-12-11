# Sensores e perfis

CPU por LibreHardwareMonitorLib diretamente, sem servidor HTTP. NVIDIA por
NVML instalada com o driver NVIDIA; a DLL não é redistribuída. UUID é chave
primária, PCI Bus ID é fallback se UUID faltar. Índice só enumera handles na
leitura, nunca é persistido como identidade. Não há fallback por nome durante
a atualização: revinculação é uma ação explícita na tela de perfis.

Cada binding guarda ID completo e tipo de métrica. Temperatura Celsius canônica,
potência W e utilização %. Fahrenheit só converte temperaturas. Barra usa
temperatura Celsius ou normalização configurável para outras métricas.
Presets só usam seleção única; CPU package/Tctl é preferido e empate bloqueia.
Dados de simulação têm IDs sim: e rótulos explícitos.

Leitura deve ser finita, atual (até 5 s), não futura e dentro da faixa da métrica.
Sem zeros substitutos. Ausência de potência não impede perfil que só usa temperatura.
Fonte: [NVML device queries](https://docs.nvidia.com/deploy/nvml-api/latest/api/group__nvmlDeviceQueries.html).
