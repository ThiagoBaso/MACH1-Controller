using Mach1.Application;
using Mach1.Core;
using Mach1.Sensors;
using Xunit;

namespace Mach1.Tests;

public sealed class SetupRegressionTests
{
    private static SensorDescriptor Cpu(string name, string metric, MetricKind kind = MetricKind.Temperature, string device = "lhm:/intelcpu/0") =>
        new(device + "/" + metric, device, "Intel CPU", name, kind, "LHM");
    private static SensorDescriptor Gpu(string device, string name, MetricKind kind) =>
        new(device + ":" + kind, device, name, "GPU " + kind, kind, "NVML");

    [Fact]
    public void CpuSelectionPrefersPackageThenCoreMaxWithoutSelectingLoadOrPower()
    {
        var max = Cpu("Core Max", "temperature/1");
        var average = Cpu("Core Average", "temperature/2");
        var power = Cpu("CPU Package", "power/0", MetricKind.Power);
        var package = Cpu("CPU Package", "temperature/0");
        Assert.Equal(max.Id, Presets.Create([average, max, power])[0].Bar.SensorId);
        Assert.Equal(package.Id, Presets.Create([average, max, power, package])[0].Bar.SensorId);
    }

    [Fact]
    public void TwoCpuPackagesRemainAmbiguousAndGpuLhmSensorIsNeverCpu()
    {
        var first = Cpu("CPU Package", "temperature/0");
        var second = Cpu("CPU Package", "temperature/0", device: "lhm:/intelcpu/1");
        Assert.StartsWith("unbound:", Presets.Create([first, second])[0].Bar.SensorId);
        Assert.StartsWith("unbound:", Presets.Create([first with { Id = "lhm:/gpu-nvidia/0/temperature/0", DeviceId = "lhm:/gpu-nvidia/0" }])[0].Bar.SensorId);
    }

    [Fact]
    public void MissingCpuBlocksMixedButDoesNotBlockGpuOnlyProfiles()
    {
        var now = DateTimeOffset.UtcNow;
        var cpu = Cpu("CPU Package", "temperature/0");
        var gpuA = Gpu("nvml:uuid:GPU-test-a", "RTX 3070", MetricKind.Temperature);
        var gpuAPower = Gpu("nvml:uuid:GPU-test-a", "RTX 3070", MetricKind.Power);
        var gpuB = Gpu("nvml:uuid:GPU-test-b", "RTX 3060 Ti", MetricKind.Temperature);
        var readings = new SensorReading[] { new(cpu, null, now, "Sem leitura"), new(gpuA, 39, now), new(gpuAPower, 50, now), new(gpuB, 36, now) };
        var presets = Presets.Create(readings.Select(r => r.Sensor).ToArray());
        var mixed = ProfileEvaluator.Evaluate(presets[0], readings, now);
        Assert.False(mixed.Success); Assert.Contains("Barra:", mixed.Message); Assert.Contains("não forneceu leitura", mixed.Message);
        Assert.NotEqual(presets[0].Top.SensorId, presets[0].Bottom.SensorId);
        Assert.True(ProfileEvaluator.Evaluate(presets[2], readings, now).Success);
    }

    [Fact]
    public void SourceChangeExplainsWhichDemoBindingNeedsRepair()
    {
        var now = DateTimeOffset.UtcNow;
        var sensor = Gpu("nvml:uuid:GPU-test-a", "RTX 3070", MetricKind.Temperature);
        var profile = new DisplayProfile { Bar = new(sensor.Id, 0), Top = new("sim:gpu-a:Temperature", 0), Bottom = new(sensor.Id, 0) };
        var result = ProfileEvaluator.Evaluate(profile, [new(sensor, 39, now)], now);
        Assert.False(result.Success); Assert.Contains("Número superior:", result.Message); Assert.Contains("vínculo demonstrativo", result.Message);
    }

    [Fact]
    public void SensorChoicesIncludeUnitsAndSource()
    {
        Assert.Contains("°C [LHM]", Cpu("CPU Package", "temperature/0").Label);
        Assert.Equal(Cpu("CPU Package", "temperature/0").Label, Cpu("CPU Package", "temperature/0").ToString());
        Assert.Contains("W [LHM]", Cpu("CPU Package", "power/0", MetricKind.Power).Label);
        Assert.Contains("% [LHM]", Cpu("CPU Total", "load/0", MetricKind.Load).Label);
    }

    [Fact]
    public void CpuExplanationDistinguishesDriverPresenceFromAccessAndNeverClaimsProof()
    {
        var explanation = CpuAccessDiagnostics.Explain(driverRegistered: true, elevated: false);
        Assert.Contains("PawnIO cadastrado", explanation);
        Assert.Contains("precisa ser confirmado", explanation);
        Assert.DoesNotContain("reinstale", explanation, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("GPU", explanation);
    }

    [Fact]
    public void OldDemoPresetsRebindByUniqueStableIdentityAndAllowRepeatedFields()
    {
        var a = Gpu("nvml:uuid:GPU-3070", "RTX 3070", MetricKind.Temperature);
        var power = Gpu("nvml:uuid:GPU-3070", "RTX 3070", MetricKind.Power);
        var legacy = new DisplayProfile { Bar = new("sim:gpu-a:Temperature", 0), Top = new("sim:gpu-a:Temperature", 0), Bottom = new("sim:gpu-a:Power", MetricKind.Power) };
        var migrated = LegacySensorBindings.BindAvailable(legacy, [a, power]);
        Assert.Equal(a.Id, migrated.Bar.SensorId); Assert.Equal(a.Id, migrated.Top.SensorId); Assert.Equal(power.Id, migrated.Bottom.SensorId);
        var realSelection = migrated with { Bar = new("previously-selected-real-id", 0) };
        Assert.Equal(realSelection.Bar, LegacySensorBindings.BindAvailable(realSelection, [a, power]).Bar);
        Assert.Equal(legacy.Bar, LegacySensorBindings.BindAvailable(legacy, [a, a with { Id = "another-gpu", DeviceId = "another-gpu" }]).Bar);
    }
}
