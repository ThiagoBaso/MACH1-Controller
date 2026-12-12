using System.ComponentModel;
using System.Text.Json;
using Mach1.Application;
using Mach1.Core;
using Mach1.Hid;
using Xunit;

namespace Mach1.Tests;

public sealed class StartupRecoveryTests
{
    [Theory]
    [InlineData("Mach1.CpuReader", false)]
    [InlineData("mach1.cpureader", false)]
    [InlineData("Mach1.Desktop", false)]
    [InlineData("Mach1.Tests", false)]
    [InlineData("MACH1 DIG", true)]
    [InlineData("MACH1_DIG", true)]
    [InlineData("DeviceDriver", true)]
    [InlineData("SomeOtherProcess", false)]
    public void OwnCpuHelperIsNotTheCompetingVendorApp(string name, bool conflict) =>
        Assert.Equal(conflict, Mach1ConflictDetector.IsConflictProcessName(name));

    [Fact]
    public void ReconnectionBackoffCapsAtThirtySecondsAndSuccessResetsIt()
    {
        var retry = new DisplayReconnectSchedule();
        var now = DateTimeOffset.Parse("2026-12-11T12:00:00Z");
        Assert.True(retry.IsDue(now));
        foreach (var seconds in new[] { 2, 5, 10, 30, 30, 30 })
        {
            Assert.Equal(TimeSpan.FromSeconds(seconds), retry.Failed(now));
            Assert.False(retry.IsDue(now.AddSeconds(seconds).AddMilliseconds(-1)));
            Assert.True(retry.IsDue(now.AddSeconds(seconds)));
            now = retry.NextAttempt;
        }
        retry.Reset();
        Assert.True(retry.IsDue(now));
        Assert.Equal(TimeSpan.FromSeconds(2), retry.Failed(now));
    }

    [Fact]
    public async Task ReconnectingDoesNotReplayTheFailedFrame()
    {
        var failed = new FakeHidTransport { NextError = new Win32Exception(31) };
        await using var queue = new SafeDisplayQueue(failed);
        await Assert.ThrowsAsync<Win32Exception>(() => queue.SendAsync(new DisplayCommand.Update(new(36, 4, 3, 0)), default));
        var connected = new FakeHidTransport();
        await queue.ChangeTransportAsync(connected, default);
        await queue.RecoverAsync(default);
        Assert.Empty(connected.Reports);
        await queue.SendAsync(new DisplayCommand.Update(new(40, 5, 4, 0)), default);
        Assert.Single(connected.Reports);
    }

    [Fact]
    public void LocalLogIncludesUnderlyingNativeFailureAndSingleLineDetails()
    {
        var directory = Path.Combine(Path.GetTempPath(), "mach1-log-test-" + Guid.NewGuid().ToString("N"));
        try
        {
            new LocalLog(directory).Write("hardware.start_failed", new InvalidOperationException("Falha na etapa USB\ncom detalhes", new Win32Exception(31)));
            var lines = File.ReadAllLines(Path.Combine(directory, "controller.log"));
            Assert.Single(lines);
            var json = lines[0][lines[0].IndexOf('{')..];
            using var document = JsonDocument.Parse(json);
            Assert.Equal("0x1F", document.RootElement.GetProperty("win32").GetString());
            Assert.Contains("Falha na etapa USB", document.RootElement.GetProperty("message").GetString());
        }
        finally { if (Directory.Exists(directory)) Directory.Delete(directory, true); }
    }
}
