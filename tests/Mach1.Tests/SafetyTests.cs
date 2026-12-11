using System.ComponentModel;
using System.Diagnostics;
using Mach1.Application;
using Mach1.Core;
using Mach1.Hid;
using Xunit;

namespace Mach1.Tests;

public sealed class SafetyTests
{
    [Theory]
    [InlineData(false, false, false, true)]
    [InlineData(true, false, false, false)]
    [InlineData(false, true, false, false)]
    [InlineData(false, false, true, false)]
    public void AutomaticStartupNeverBypassesTestModeBadSettingsOrFatalLatch(bool offline, bool invalid, bool fault, bool expected) =>
        Assert.Equal(expected, StartupPolicy.MayOpenDisplay(offline, invalid, fault));
    private static readonly DisplayCommand Command = new DisplayCommand.Update(new(36, 4, 3, 0));
    private static HidCandidate Target => new(@"\\?\hid#vid_1a2c&pid_4d84&mi_01&col07#7&abc&0&0006#{4d1e55b2-f16f-11cf-88cb-001111000030}", 0x1A2C, 0x4D84, 0xFF01, 1, 64, true);

    [Fact]
    public void ExactDeviceAndCapabilitiesAreRequired()
    {
        Assert.Equal(Target, HidTargetPolicy.Select([Target]));
        Assert.Throws<InvalidOperationException>(() => HidTargetPolicy.Select([]));
        Assert.Throws<InvalidOperationException>(() => HidTargetPolicy.Select([Target, Target]));
        foreach (var candidate in new[] { Target with { Path = "USB Gaming Keyboard" }, Target with { VendorId = 1 },
            Target with { ProductId = 0x4D85 }, Target with { UsagePage = 1 }, Target with { Usage = 2 },
            Target with { Path = Target.Path.Replace("mi_01", "mi_00") }, Target with { Path = Target.Path.Replace("col07", "col01") },
            Target with { FeatureLength = 65 }, Target with { FeatureLength = 63 }, Target with { HasReportId7 = false } })
            Assert.Throws<InvalidOperationException>(() => HidTargetPolicy.Select([candidate]));
    }

    [Fact]
    public async Task Fatal1FLatchesAndModeChangeCannotBypass()
    {
        var fake = new FakeHidTransport { NextError = new Win32Exception(0x1F) };
        await using var queue = new SafeDisplayQueue(fake);
        await Assert.ThrowsAsync<Win32Exception>(() => queue.SendAsync(Command, default));
        Assert.True(queue.Faulted); Assert.Contains("0x1F", queue.Status);
        await Assert.ThrowsAsync<InvalidOperationException>(() => queue.SendAsync(new DisplayCommand.Off(), default));
        Assert.Empty(fake.Reports);
        var replacement = new FakeHidTransport(); await queue.ChangeTransportAsync(replacement, default);
        await Assert.ThrowsAsync<InvalidOperationException>(() => queue.SendAsync(Command, default));
        await queue.RecoverManuallyAsync(default); await queue.SendAsync(Command, default);
        Assert.Single(replacement.Reports);
    }

    [Fact]
    public async Task ConcurrentCommandsAreSerializedAtLeastOneSecondApart()
    {
        var transport = new RecordingTransport(); await using var queue = new SafeDisplayQueue(transport);
        await Task.WhenAll(queue.SendAsync(Command, default), queue.SendAsync(Command, default), queue.SendAsync(Command, default));
        Assert.Equal(3, transport.Starts.Count); Assert.Equal(1, transport.MaxConcurrent);
        for (var i = 1; i < transport.Starts.Count; i++)
            Assert.True(Stopwatch.GetElapsedTime(transport.Starts[i - 1], transport.Starts[i]).TotalSeconds >= 0.99);
    }

    [Fact]
    public async Task CancelWhileWaitingNeverSendsAndDoesNotLatch()
    {
        var fake = new FakeHidTransport(); await using var queue = new SafeDisplayQueue(fake);
        await queue.SendAsync(Command, default);
        using var cancellation = new CancellationTokenSource(30);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => queue.SendAsync(Command, cancellation.Token));
        Assert.Single(fake.Reports); Assert.False(queue.Faulted);
    }

    [Fact]
    public async Task ShutdownIsIdempotentAndRejectsFurtherCommands()
    {
        var fake = new FakeHidTransport(); var queue = new SafeDisplayQueue(fake);
        await queue.DisposeAsync(); await queue.DisposeAsync();
        await Assert.ThrowsAsync<ObjectDisposedException>(() => queue.SendAsync(Command, default));
        Assert.Empty(fake.Reports);
    }

    [Fact]
    public async Task SensorExpiryWhileQueuedPreventsSendWithoutFaultingHid()
    {
        var transport = new FakeHidTransport(); await using var queue = new SafeDisplayQueue(transport);
        await queue.SendAsync(Command, default);
        await Assert.ThrowsAsync<InvalidOperationException>(() => queue.SendAsync(Command, default, () => false));
        Assert.Single(transport.Reports); Assert.False(queue.Faulted);
    }

    [Fact]
    public async Task TimeoutLatchesAndPendingNativeCallPreventsRecoveryOrReplacement()
    {
        var busy = new BusyTransport(); await using var queue = new SafeDisplayQueue(busy);
        await Assert.ThrowsAsync<TimeoutException>(() => queue.SendAsync(Command, default));
        await Assert.ThrowsAsync<InvalidOperationException>(() => queue.RecoverManuallyAsync(default));
        await Assert.ThrowsAsync<InvalidOperationException>(() => queue.ChangeTransportAsync(new FakeHidTransport(), default));
    }

    private sealed class RecordingTransport : IHidTransport
    {
        public bool IsReal => false; public bool IsBusy => false;
        public List<long> Starts { get; } = [];
        private int _concurrent;
        public int MaxConcurrent { get; private set; }
        public async Task SendAsync(DisplayCommand command, CancellationToken cancellationToken)
        {
            Starts.Add(Stopwatch.GetTimestamp()); _concurrent++; MaxConcurrent = Math.Max(MaxConcurrent, _concurrent);
            await Task.Delay(10, cancellationToken); _concurrent--;
        }
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
    private sealed class BusyTransport : IHidTransport
    {
        public bool IsReal => false; public bool IsBusy => true;
        public Task SendAsync(DisplayCommand command, CancellationToken token) => throw new TimeoutException();
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
