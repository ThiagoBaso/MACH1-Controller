# Arquitetura

Core: domínio e encoder puro. Sensors: LHM incorporada, NVML e fake.
Hid: descoberta Win32, transporte tipado e fake. Application: validação,
persistência, logs, rotação e fila serializada com bloqueio fatal.
Desktop: WPF, MVVM, preview, bandeja e integração de login por usuário.
Tests: unitários e integração fake, sem abrir HID nem inicializar sensores reais.

A aplicação inicia asInvoker. Não há helper elevado nesta versão: ele exigiria
instalação, autenticação de IPC e homologação adicional. O fallback é acesso
direto com privilégios do processo e diagnóstico explícito de acesso negado.
Não há autoelevação, serviços, tarefas agendadas ou reconexão automática.
Mudanças de modo e comandos usam a mesma fila. Uma falha bloqueia a sessão,
inclusive OFF, até recuperação manual explícita. Suspensão revoga acesso real.
