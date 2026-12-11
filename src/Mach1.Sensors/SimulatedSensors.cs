using Mach1.Core;

namespace Mach1.Sensors;

public sealed class SimulatedSensors : ISensorProvider
{
    public string Status => "SIMULAÇÃO · valores demonstrativos, sem acesso a sensores físicos";
    public Task<IReadOnlyList<SensorReading>> ReadAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var now = DateTimeOffset.UtcNow;
        var wave = Math.Sin(now.ToUnixTimeMilliseconds() / 6000.0) * 4;
        IReadOnlyList<SensorReading> readings =
        [
            Reading("cpu", "CPU simulada", "CPU Package", MetricKind.Temperature, 45 + wave),
            Reading("cpu", "CPU simulada", "CPU Package", MetricKind.Power, 35 + wave),
            Reading("cpu", "CPU simulada", "CPU Total", MetricKind.Load, 25 + wave),
            Reading("gpu-a", "RTX 3070 simulada", "GPU Core", MetricKind.Temperature, 39 + wave),
            Reading("gpu-a", "RTX 3070 simulada", "GPU Power", MetricKind.Power, 50 + wave),
            Reading("gpu-a", "RTX 3070 simulada", "GPU Load", MetricKind.Load, 20 + wave),
            Reading("gpu-b", "RTX 3060 Ti simulada", "GPU Core", MetricKind.Temperature, 36 + wave),
            Reading("gpu-b", "RTX 3060 Ti simulada", "GPU Power", MetricKind.Power, 40 + wave),
            Reading("gpu-b", "RTX 3060 Ti simulada", "GPU Load", MetricKind.Load, 10 + wave)
        ];
        return Task.FromResult(readings);
        SensorReading Reading(string id, string device, string name, MetricKind kind, double value) =>
            new(new($"sim:{id}:{kind}", $"sim:{id}", device, name, kind, "Simulação"), value, now);
    }
    public void Dispose() { }
}
