using System.Diagnostics;
using Mach1.Core;
using Mach1.Hid;

namespace Mach1.Application;

/// <summary>Serial backpressure: at most one in-flight command. Fatal errors latch across mode changes.</summary>
public sealed class SafeDisplayQueue(IHidTransport transport, TimeProvider? clock = null) : IAsyncDisposable
{
    private readonly SemaphoreSlim _gate = new(1);
    private readonly TimeProvider _clock = clock ?? TimeProvider.System;
    private IHidTransport _transport = transport;
    private long? _lastAttempt;
    private bool _disposed;
    public bool Faulted { get; private set; }
    public string Status { get; private set; } = "Simulação pronta";
    public DateTimeOffset? LastSuccess { get; private set; }
    public bool IsReal => _transport.IsReal;
    public bool IsBusy => _transport.IsBusy;

    public async Task SendAsync(DisplayCommand command, CancellationToken cancellationToken, Func<bool>? stillValid = null)
    {
        // Validate before entering the queue, even when an implementation ignores the encoder.
        DisplayEncoder.Encode(command);
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (Faulted) throw new InvalidOperationException("HID interrompido. Aguardando uma nova conexão validada.");
            if (_lastAttempt is { } last)
            {
                var remaining = TimeSpan.FromSeconds(1) - _clock.GetElapsedTime(last);
                if (remaining > TimeSpan.Zero)
                    await Task.Delay(remaining, _clock, cancellationToken).ConfigureAwait(false);
            }
            cancellationToken.ThrowIfCancellationRequested();
            if (stillValid is not null && !stillValid())
                throw new InvalidOperationException("Leitura expirou enquanto aguardava a fila; nenhum envio realizado.");
            _lastAttempt = _clock.GetTimestamp();
            try
            {
                await _transport.SendAsync(command, cancellationToken).ConfigureAwait(false);
                LastSuccess = _clock.GetUtcNow();
                Status = _transport.IsReal ? "Enviado ao display" : "Envio simulado (sem USB)";
            }
            catch (Exception ex)
            {
                // Cancellation during an actual attempt is also uncertain: never retry automatically.
                Faulted = true;
                Status = ex is System.ComponentModel.Win32Exception win32
                    ? $"Falha HID 0x{win32.NativeErrorCode:X}: envio interrompido. Verifique a conexão e o acesso ao dispositivo."
                    : $"Falha {ex.GetType().Name}: envio interrompido; aguardando reconexão.";
                await _transport.DisposeAsync().ConfigureAwait(false);
                throw;
            }
        }
        finally { _gate.Release(); }
    }

    public async Task ChangeTransportAsync(IHidTransport next, CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (_transport.IsBusy) throw new InvalidOperationException("Chamada nativa ainda pendente.");
            await _transport.DisposeAsync().ConfigureAwait(false);
            _transport = next;
            Status = Faulted ? "Aguardando recuperação da conexão" : next.IsReal ? "Hardware autorizado nesta sessão" : "Simulação pronta";
        }
        finally { _gate.Release(); }
    }

    public Task RecoverManuallyAsync(CancellationToken cancellationToken) => RecoverAsync(cancellationToken);

    public async Task RecoverAsync(CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (_transport.IsBusy) throw new InvalidOperationException("Aguarde terminar a chamada nativa; não abra outra instância.");
            Faulted = false;
            Status = "Conexão liberada após validação; nenhum comando enviado";
        }
        finally { _gate.Release(); }
    }

    public async ValueTask DisposeAsync()
    {
        await _gate.WaitAsync().ConfigureAwait(false);
        try { if (!_disposed) { _disposed = true; await _transport.DisposeAsync().ConfigureAwait(false); } }
        finally { _gate.Release(); }
    }
}
