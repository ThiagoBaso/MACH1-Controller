using System.Text.Json;
using Mach1.Application;
using Mach1.Core;
using Xunit;

namespace Mach1.Tests;

public sealed class ConfigurationTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "Mach1.Tests", Guid.NewGuid().ToString("N"));
    [Fact]
    public async Task RoundTripAtomicBackupAndCorruptionRecovery()
    {
        var store = new ConfigurationStore(_directory);
        var config = new AppConfiguration();
        await store.SaveAsync(config); Assert.Equal(config.Profiles[0], (await store.LoadAsync()).Profiles[0]);
        await store.SaveAsync(config with { IntervalSeconds = 2 });
        Assert.True(File.Exists(store.FilePath + ".bak")); Assert.Empty(Directory.GetFiles(_directory, "*.tmp"));
        await File.WriteAllTextAsync(store.FilePath, "{broken");
        var recovered = await store.LoadAsync(); Assert.Equal(1, recovered.IntervalSeconds); Assert.NotNull(store.LastWarning);
        Assert.Equal("{broken", await File.ReadAllTextAsync(store.FilePath));
    }

    [Fact]
    public void MigrationDoesNotAuthorizeStartupOrHardware()
    {
        var json = JsonSerializer.Serialize(new AppConfiguration { SchemaVersion = 1, StartWithWindows = true }, ConfigurationStore.JsonOptions);
        var config = ConfigurationStore.Parse(json);
        Assert.Equal(2, config.SchemaVersion); Assert.False(config.StartWithWindows);
        Assert.DoesNotContain("RealHid", JsonSerializer.Serialize(config));
    }

    [Fact]
    public void RejectUnknownSchemaBadIntervalsAndInvalidBindings()
    {
        Assert.Throws<InvalidDataException>(() => ConfigurationStore.Parse("{\"SchemaVersion\":99}"));
        Assert.Throws<InvalidDataException>(() => ConfigurationStore.Parse("{\"SchemaVersion\":2,\"Profiles\":[null]}"));
        foreach (var interval in new[] { -1, 0, 61 }) Assert.Throws<InvalidDataException>(() => ConfigurationValidator.Validate(new() { IntervalSeconds = interval }));
        Assert.Throws<InvalidDataException>(() => ConfigurationValidator.Validate(new() { Profiles = [] }));
        var profile = new DisplayProfile();
        Assert.Throws<InvalidDataException>(() => ConfigurationValidator.Validate(new() { Profiles = [profile, profile] }));
        Assert.Throws<InvalidDataException>(() => ConfigurationValidator.Validate(new() { Profiles = [profile with { DurationSeconds = 0 }] }));
        Assert.Throws<InvalidDataException>(() => ConfigurationValidator.Validate(new() { Profiles = [profile with { BarMin = double.NaN }] }));
        Assert.Throws<InvalidDataException>(() => ConfigurationValidator.Validate(new() { Profiles = [profile with { Bar = new("", 0) }] }));
    }

    [Fact]
    public async Task CancelledWriteKeepsPreviousConfigurationAndRemovesTemporaryFile()
    {
        var store = new ConfigurationStore(_directory); var original = new AppConfiguration();
        await store.SaveAsync(original);
        using var canceled = new CancellationTokenSource(); canceled.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => store.SaveAsync(original with { IntervalSeconds = 5 }, canceled.Token));
        Assert.Equal(1, (await store.LoadAsync()).IntervalSeconds);
        Assert.Empty(Directory.GetFiles(_directory, "*.tmp"));
    }

    [Fact]
    public void LogsRotateAndNeverIncludeExceptionPayloadOrUsbBytes()
    {
        Directory.CreateDirectory(_directory); var log = new LocalLog(_directory);
        var path = Path.Combine(_directory, "controller.log");
        for (var index = 0; index < 5; index++) { File.WriteAllText(path, new string('x', 1_048_577)); log.Write("send.failed", new IOException(@"C:\Users\Private\USB-07-00")); }
        Assert.True(File.Exists(path + ".3")); Assert.False(File.Exists(path + ".4"));
        var current = File.ReadAllText(path); Assert.Contains("IOException", current);
        Assert.DoesNotContain("Private", current); Assert.DoesNotContain("USB-07", current);
    }

    [Fact]
    public async Task DefaultLoadDoesNotWriteAnything()
    {
        var store = new ConfigurationStore(_directory); var loaded = await store.LoadAsync();
        Assert.NotEmpty(loaded.Profiles); Assert.False(Directory.Exists(_directory));
    }
    public void Dispose() { if (Directory.Exists(_directory)) Directory.Delete(_directory, true); }
}
