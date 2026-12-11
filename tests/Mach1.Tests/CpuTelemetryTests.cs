using Mach1.Core;
using Mach1.Sensors;
using Xunit;

namespace Mach1.Tests;

public class CpuTelemetryTests
{
    [Fact]
    public void ProtectedPowerReplacesOnlyMatchingCpuSensor()
    {
        var now = DateTimeOffset.UtcNow;
        var sensor = new SensorDescriptor("lhm:/intelcpu/0/power/0", "lhm:/intelcpu/0", "CPU", "CPU Package", MetricKind.Power, "LHM");
        var local = new SensorReading(sensor, null, now, "Indisponível");
        var elevated = new SensorReading(sensor, 37.5, now);
        Assert.Equal(37.5, Assert.Single(CpuTelemetry.Merge([local], [elevated], now)).Value);
        Assert.Null(Assert.Single(CpuTelemetry.Merge([local], [elevated with { Sensor = sensor with { DeviceId = "lhm:/intelcpu/1" } }], now)).Value);
        Assert.Null(Assert.Single(CpuTelemetry.Merge([local], [elevated with { Timestamp = now.AddSeconds(-6) }], now)).Value);
        Assert.Null(Assert.Single(CpuTelemetry.Merge([local], [elevated with { Value = 0 }], now)).Value);
        Assert.All(CpuTelemetry.Merge([local, local], [elevated], now), row => Assert.Null(row.Value));
    }
}
