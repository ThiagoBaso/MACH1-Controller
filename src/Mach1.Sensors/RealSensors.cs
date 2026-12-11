using LibreHardwareMonitor.Hardware;
using Mach1.Core;

namespace Mach1.Sensors;

/// <summary>Must be constructed and used on the sensor worker, only after explicit user choice.</summary>
public sealed class RealSensors : ISensorProvider
{
    private Computer? _computer;
    private NvidiaSensors? _nvidia;
    private bool _initialized;
    private string _cpuStatus = "CPU ainda não iniciada";
    private string _gpuStatus = "NVML ainda não iniciada";
    public string Status => $"{_cpuStatus} · {_gpuStatus}";

    public Task<IReadOnlyList<SensorReading>> ReadAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!_initialized)
        {
            _initialized = true;
            try
            {
                _computer = new Computer { IsCpuEnabled = true, IsGpuEnabled = false, IsMotherboardEnabled = false,
                    IsControllerEnabled = false, IsStorageEnabled = false, IsMemoryEnabled = false, IsNetworkEnabled = false };
                _computer.Open();
                _cpuStatus = "CPU · LHM incorporada";
            }
            catch (Exception) { _cpuStatus = "CPU indisponível: verifique permissões/driver LHM"; _computer?.Close(); _computer = null; }
            try { _nvidia = new NvidiaSensors(); _gpuStatus = "GPU · NVML"; }
            catch (Exception) { _gpuStatus = "NVML indisponível: verifique driver NVIDIA"; }
        }
        var result = new List<SensorReading>();
        if (_computer is not null)
        {
            try
            {
                foreach (var hardware in _computer.Hardware.Where(h => h.HardwareType == HardwareType.Cpu))
                    ReadHardware(hardware, result, cancellationToken);
                result = CpuSensorFilter.Apply(result).ToList();
                _cpuStatus = result.Any(r => r.Sensor.Kind == MetricKind.Temperature && r.Value.HasValue)
                    ? "CPU · LHM incorporada" : CpuAccessDiagnostics.DescribeMissingTemperature();
            }
            catch (Exception ex) when (ex is not OperationCanceledException) { _cpuStatus = "CPU: falha de leitura (sem substituição por zero)"; result.Clear(); }
        }
        if (_nvidia is not null)
        {
            try { result.AddRange(_nvidia.Read()); _gpuStatus = "GPU · NVML (UUID/PCI)"; }
            catch (Exception) { _gpuStatus = "GPU: falha NVML; nenhuma leitura substituta"; }
        }
        return Task.FromResult<IReadOnlyList<SensorReading>>(result);
    }

    private static void ReadHardware(IHardware hardware, List<SensorReading> readings, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        hardware.Update();
        foreach (var sensor in hardware.Sensors)
        {
            MetricKind? kind = sensor.SensorType switch { SensorType.Temperature => MetricKind.Temperature,
                SensorType.Power => MetricKind.Power, SensorType.Load => MetricKind.Load, _ => null };
            if (kind is null) continue;
            readings.Add(new(new("lhm:" + sensor.Identifier, "lhm:" + hardware.Identifier, hardware.Name,
                sensor.Name, kind.Value, "LHM"), sensor.Value, DateTimeOffset.UtcNow,
                sensor.Value.HasValue ? null : kind == MetricKind.Temperature ? "LHM não forneceu valor; verifique o acesso à CPU/PawnIO." : "LHM não forneceu valor."));
        }
        foreach (var sub in hardware.SubHardware) ReadHardware(sub, readings, token);
    }

    public void Dispose() { _nvidia?.Dispose(); _computer?.Close(); }
}
