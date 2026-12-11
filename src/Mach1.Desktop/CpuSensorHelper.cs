using System.Diagnostics;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using LibreHardwareMonitor.Hardware;
using Mach1.Core;
using Mach1.Sensors;

namespace Mach1.Desktop;

/// <summary>One-way CPU telemetry from an explicitly elevated child; no HID API or commands.</summary>
internal sealed class CpuSensorHelper : ICpuSensorReader
{
    private readonly NamedPipeServerStream _pipe;
    private readonly Process _process;
    private readonly CancellationTokenSource _stop = new();
    private readonly Task _reader;
    private readonly object _gate = new();
    private SensorReading? _last;
    private CpuSensorHelper(NamedPipeServerStream pipe, Process process)
    {
        _pipe = pipe; _process = process; _reader = ReadAsync();
    }
    public SensorReading? Current { get { lock (_gate) return _last; } }

    public static async Task<CpuSensorHelper> StartAsync(CancellationToken token, bool fakeForSmoke = false)
    {
        var pipeName = "Mach1.Cpu." + Guid.NewGuid().ToString("N");
        var pipe = new NamedPipeServerStream(pipeName, PipeDirection.In, 1, PipeTransmissionMode.Byte,
            PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly, 4096, 4096);
        Process? process = null;
        try
        {
            var exe = Environment.ProcessPath ?? throw new InvalidOperationException("Executável não localizado.");
            var info = new ProcessStartInfo(exe) { UseShellExecute = true, WindowStyle = ProcessWindowStyle.Hidden };
            if (!fakeForSmoke) info.Verb = "runas";
            info.ArgumentList.Add(fakeForSmoke ? "--cpu-helper-smoke" : "--cpu-sensor-helper"); info.ArgumentList.Add(pipeName);
            info.ArgumentList.Add(Environment.ProcessId.ToString(System.Globalization.CultureInfo.InvariantCulture));
            process = Process.Start(info) ?? throw new InvalidOperationException("Não foi possível abrir o leitor de CPU.");
            await pipe.WaitForConnectionAsync(token).WaitAsync(TimeSpan.FromSeconds(30), token);
            if (!Native.GetNamedPipeClientProcessId(pipe.SafePipeHandle, out var clientPid) || clientPid != process.Id)
                throw new InvalidOperationException("Origem do leitor de CPU não corresponde ao processo autorizado.");
            return new CpuSensorHelper(pipe, process);
        }
        catch
        {
            pipe.Dispose();
            if (process is not null) { try { if (!process.HasExited) process.Kill(); } catch (InvalidOperationException) { } process.Dispose(); }
            throw;
        }
    }

    private async Task ReadAsync()
    {
        try
        {
            var length = new byte[4];
            while (!_stop.IsCancellationRequested)
            {
                await _pipe.ReadExactlyAsync(length, _stop.Token);
                var size = BitConverter.ToInt32(length);
                if (size is < 1 or > 4096) throw new InvalidDataException("Mensagem do sensor fora do limite.");
                var payload = new byte[size]; await _pipe.ReadExactlyAsync(payload, _stop.Token);
                var reading = JsonSerializer.Deserialize<SensorReading>(payload);
                if (reading is null) { lock (_gate) _last = null; continue; }
                if (reading.Sensor.Source != "LHM" || reading.Sensor.Kind != MetricKind.Temperature ||
                    !reading.Sensor.Id.StartsWith("lhm:/", StringComparison.Ordinal) ||
                    !reading.IsValid(DateTimeOffset.UtcNow, TimeSpan.FromSeconds(5)))
                    throw new InvalidDataException("Leitura da CPU inválida.");
                lock (_gate) _last = reading;
            }
        }
        catch (Exception ex) when (ex is IOException or OperationCanceledException or JsonException or InvalidDataException or ObjectDisposedException) { lock (_gate) _last = null; }
    }

    public async ValueTask DisposeAsync()
    {
        _stop.Cancel(); _pipe.Dispose();
        try { await _reader; } catch (OperationCanceledException) { }
        // Closing the pipe ends the helper. Never kill third-party processes.
        _process.Dispose(); _stop.Dispose();
    }

    public static async Task RunChildAsync(string pipeName, int expectedParent, bool fakeForSmoke = false)
    {
        if ((!fakeForSmoke && !WindowsIntegration.IsAdministrator()) || !pipeName.StartsWith("Mach1.Cpu.", StringComparison.Ordinal) ||
            pipeName.Length != "Mach1.Cpu.".Length + 32 || !Guid.TryParseExact(pipeName["Mach1.Cpu.".Length..], "N", out _)) return;
        using var pipe = new NamedPipeClientStream(".", pipeName, PipeDirection.Out, PipeOptions.Asynchronous);
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        await pipe.ConnectAsync(timeout.Token);
        if (!Native.GetNamedPipeServerProcessId(pipe.SafePipeHandle, out var serverPid) || serverPid != expectedParent) return;
        if (fakeForSmoke)
        {
            var fake = new SensorReading(new("lhm:/intelcpu/0/temperature/8", "lhm:/intelcpu/0", "CPU simulada", "CPU Package", MetricKind.Temperature, "LHM"), 39, DateTimeOffset.UtcNow);
            var bytes = JsonSerializer.SerializeToUtf8Bytes(fake);
            await pipe.WriteAsync(BitConverter.GetBytes(bytes.Length)); await pipe.WriteAsync(bytes); await pipe.FlushAsync();
            await Task.Delay(1000); return;
        }
        var computer = new Computer { IsCpuEnabled = true };
        try
        {
            computer.Open();
            while (pipe.IsConnected)
            {
                var rows = new List<SensorReading>();
                foreach (var cpu in computer.Hardware.Where(h => h.HardwareType == HardwareType.Cpu))
                {
                    cpu.Update();
                    foreach (var sensor in cpu.Sensors.Where(s => s.SensorType == SensorType.Temperature))
                        rows.Add(new(new("lhm:" + sensor.Identifier, "lhm:" + cpu.Identifier, cpu.Name, sensor.Name,
                            MetricKind.Temperature, "LHM"), sensor.Value, DateTimeOffset.UtcNow));
                }
                var readings = CpuSensorFilter.Apply(rows);
                // More than one physical CPU is ambiguous for this helper.
                var reading = readings.Count == 1 && readings[0].IsValid(DateTimeOffset.UtcNow, TimeSpan.FromSeconds(5)) ? readings[0] : null;
                var data = JsonSerializer.SerializeToUtf8Bytes(reading);
                if (data.Length > 4096) throw new InvalidDataException();
                await pipe.WriteAsync(BitConverter.GetBytes(data.Length)); await pipe.WriteAsync(data); await pipe.FlushAsync();
                await Task.Delay(1000);
            }
        }
        catch (IOException) { /* Parent closed the session. */ }
        finally { computer.Close(); }
    }

    private static class Native
    {
        [DllImport("kernel32.dll", SetLastError = true)] [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool GetNamedPipeClientProcessId(Microsoft.Win32.SafeHandles.SafePipeHandle pipe, out uint id);
        [DllImport("kernel32.dll", SetLastError = true)] [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool GetNamedPipeServerProcessId(Microsoft.Win32.SafeHandles.SafePipeHandle pipe, out uint id);
    }
}
