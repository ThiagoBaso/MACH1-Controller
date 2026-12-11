using Mach1.Application;
using Mach1.Core;
using Mach1.Hid;
using Mach1.Sensors;
using Xunit;

namespace Mach1.Tests;

public sealed class ProfileTests
{
    internal static readonly DateTimeOffset Now = DateTimeOffset.UtcNow;
    internal static SensorReading Row(string id, double? value, MetricKind kind = MetricKind.Temperature) =>
        new(new(id, id.Split(':')[0], "GPU " + id, "Core", kind, "Fake"), value, Now);
    internal static DisplayProfile Profile => new() { Name = "Misto", Bar = new("cpu", 0), Top = new("uuid-a", 0), Bottom = new("uuid-b", 0) };
    internal static SensorReading[] Rows => [Row("cpu", 45), Row("uuid-a", 39), Row("uuid-b", 36)];

    [Fact]
    public void IndependentFieldsAndGpuReordering()
    {
        var first = ProfileEvaluator.Evaluate(Profile, Rows, Now);
        var reverse = ProfileEvaluator.Evaluate(Profile, Rows.Reverse().ToArray(), Now);
        Assert.True(first.Success); Assert.Equal(first.Frame, reverse.Frame);
        Assert.Equal(39, first.Frame!.Top); Assert.Equal(36, first.Frame.Bottom); Assert.Equal(4, first.Frame.BarLevel);
        Assert.True(first.UnitMismatch);
    }

    [Theory]
    [InlineData("uuid-a")]
    [InlineData("uuid-b")]
    [InlineData("cpu")]
    public async Task AReadingCanDriveEveryDisplayField(string id)
    {
        var profile = Profile with { Bar = new(id, 0), Top = new(id, 0), Bottom = new(id, 0) };
        var rows = Rows;
        var result = ProfileEvaluator.Evaluate(profile, rows, Now);
        Assert.True(result.Success, result.Message);
        Assert.Equal(rows.Single(r => r.Sensor.Id == id).Value, result.Frame!.Top);
        Assert.Equal(result.Frame.Top, result.Frame.Bottom);
        var fake = new FakeHidTransport(); await using var queue = new SafeDisplayQueue(fake);
        await queue.SendAsync(new DisplayCommand.Update(result.Frame), default);
        Assert.Single(fake.Reports);
        Assert.Equal(fake.Reports[0][1..4], fake.Reports[0][5..8]);
    }

    [Theory]
    [InlineData(null)] [InlineData(double.NaN)] [InlineData(double.PositiveInfinity)] [InlineData(-1.0)] [InlineData(131.0)]
    public void InvalidSensorBlocksWholeProfile(double? value)
    {
        var rows = Rows; rows[0] = Row("cpu", value);
        Assert.False(ProfileEvaluator.Evaluate(Profile, rows, Now).Success);
    }

    [Fact]
    public void MissingAmbiguousStaleFutureAndWrongKindBlock()
    {
        Assert.False(ProfileEvaluator.Evaluate(Profile, Rows.Take(2).ToArray(), Now).Success);
        Assert.False(ProfileEvaluator.Evaluate(Profile, Rows.Append(Rows[0]).ToArray(), Now).Success);
        Assert.False(ProfileEvaluator.Evaluate(Profile, Rows, Now.AddSeconds(6)).Success);
        Assert.False(ProfileEvaluator.Evaluate(Profile, Rows, Now.AddSeconds(-1)).Success);
        var rows = Rows; rows[0] = Row("cpu", 30, MetricKind.Load);
        Assert.False(ProfileEvaluator.Evaluate(Profile, rows, Now).Success);
    }

    [Fact]
    public void FahrenheitOnlyConvertsTemperatures()
    {
        var profile = Profile with { Unit = TemperatureUnit.Fahrenheit, Bottom = new("power", MetricKind.Power) };
        var result = ProfileEvaluator.Evaluate(profile, [Row("cpu", 90), Row("uuid-a", 35), Row("power", 50, MetricKind.Power)], Now);
        Assert.True(result.Success); Assert.Equal(95, result.Frame!.Top); Assert.Equal(50, result.Frame.Bottom);
        Assert.True(result.BarSaturated); Assert.False(result.UnitMismatch);
    }

    [Fact]
    public async Task FullPipelineUsesOnlyFake()
    {
        using var sensors = new SimulatedSensors();
        var readings = await sensors.ReadAsync(default);
        var presets = Presets.Create(readings.Select(r => r.Sensor).ToArray());
        var result = ProfileEvaluator.Evaluate(presets[0], readings, DateTimeOffset.UtcNow);
        Assert.True(result.Success);
        var transport = new FakeHidTransport(); await using var queue = new SafeDisplayQueue(transport);
        await queue.SendAsync(new DisplayCommand.Update(result.Frame!), default);
        Assert.Single(transport.Reports); Assert.False(queue.IsReal);
        Assert.Equal(DisplayEncoder.Encode(new DisplayCommand.Update(result.Frame!)), transport.Reports[0]);
    }

    [Fact]
    public void PresetsDoNotGuessWhenTwoMatchingCardsExist()
    {
        var cards = new[] { Row("a", 30).Sensor with { DeviceName = "RTX 3070" }, Row("b", 30).Sensor with { DeviceName = "RTX 3070" } };
        Assert.StartsWith("unbound:", Presets.Create(cards)[0].Top.SensorId);
    }

    [Fact]
    public void RotationHonorsEnabledOrderDurationAndManualChoice()
    {
        var clock = new ManualTimeProvider();
        var p1 = Profile with { DurationSeconds = 5 }; var p2 = Profile with { Id = Guid.NewGuid(), Name = "B" };
        var disabled = Profile with { Id = Guid.NewGuid(), Enabled = false };
        var config = new AppConfiguration { Profiles = [p1, disabled, p2], RotateProfiles = true, ActiveProfileId = p1.Id };
        var rotation = new ProfileRotation(clock);
        Assert.Equal(p1, rotation.Select(config)); clock.Advance(TimeSpan.FromSeconds(4)); Assert.Equal(p1, rotation.Select(config));
        clock.Advance(TimeSpan.FromSeconds(1)); Assert.Equal(p2, rotation.Select(config));
        Assert.Equal(p1, rotation.Select(config with { RotateProfiles = false }));
        Assert.Null(rotation.Select(config with { Profiles = [disabled] }));
    }
}

internal sealed class ManualTimeProvider : TimeProvider
{
    private long _ticks;
    public override long TimestampFrequency => TimeSpan.TicksPerSecond;
    public override long GetTimestamp() => _ticks;
    public override DateTimeOffset GetUtcNow() => DateTimeOffset.UnixEpoch.AddTicks(_ticks);
    public void Advance(TimeSpan time) => _ticks += time.Ticks;
}
