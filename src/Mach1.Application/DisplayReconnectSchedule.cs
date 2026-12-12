namespace Mach1.Application;

/// <summary>Retry connection discovery after failures; never replay a captured command.</summary>
public sealed class DisplayReconnectSchedule
{
    private static readonly int[] Delays = [2, 5, 10, 30];
    public int Failures { get; private set; }
    public DateTimeOffset NextAttempt { get; private set; } = DateTimeOffset.MinValue;
    public bool IsDue(DateTimeOffset now) => now >= NextAttempt;
    public TimeSpan Failed(DateTimeOffset now)
    {
        var delay = TimeSpan.FromSeconds(Delays[Math.Min(Failures, Delays.Length - 1)]);
        if (Failures < int.MaxValue) Failures++;
        NextAttempt = now + delay;
        return delay;
    }
    public void Reset() { Failures = 0; NextAttempt = DateTimeOffset.MinValue; }
}
