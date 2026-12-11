using Mach1.Core;
using Mach1.Sensors;
using Xunit;

namespace Mach1.Tests;

public sealed class CpuSensorFilterTests
{
    private static SensorReading Row(string name, string id, MetricKind kind, double? value) =>
        new(new("lhm:/intelcpu/0/" + id, "lhm:/intelcpu/0", "Intel CPU", name, kind, "LHM"), value, DateTimeOffset.UtcNow);

    [Fact]
    public void PreservesGeneralPackageIdAndHidesEveryCoreAndDistance()
    {
        var package = Row("CPU Package", "temperature/8", MetricKind.Temperature, 46);
        var filtered = CpuSensorFilter.Apply([Row("CPU Core #1", "temperature/0", 0, 44), Row("CPU Core #1 Distance to TjMax", "temperature/9", 0, 56),
            Row("Core Max", "temperature/6", 0, 47), package, Row("CPU Total", "load/0", MetricKind.Load, 20)]);
        Assert.Single(filtered, r => r.Sensor.Kind == MetricKind.Temperature);
        Assert.Contains(package, filtered); Assert.Contains(filtered, r => r.Sensor.Name == "CPU Total");
    }

    [Fact]
    public void MissingPackageDoesNotFallBackToAHotterCoreOrInventAValue()
    {
        var package = Row("CPU Package", "temperature/8", 0, null);
        var filtered = CpuSensorFilter.Apply([package, Row("Core Max", "temperature/6", 0, 47), Row("CPU Package", "power/0", MetricKind.Power, 0)]);
        Assert.Null(Assert.Single(filtered, r => r.Sensor.Kind == MetricKind.Temperature).Value);
        Assert.Null(Assert.Single(filtered, r => r.Sensor.Kind == MetricKind.Power).Value);
    }

    [Fact]
    public void MultipleSamePriorityRemainAmbiguous()
    {
        var filtered = CpuSensorFilter.Apply([Row("CPU Package", "temperature/0", 0, 45), Row("CPU Package", "temperature/1", 0, 46)]);
        Assert.Empty(filtered);
    }
}
