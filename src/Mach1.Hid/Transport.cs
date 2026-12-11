using Mach1.Core;

namespace Mach1.Hid;

public interface IHidTransport : IAsyncDisposable
{
    bool IsReal { get; }
    bool IsBusy { get; }
    Task SendAsync(DisplayCommand command, CancellationToken cancellationToken);
}

public sealed class FakeHidTransport : IHidTransport
{
    private readonly List<byte[]> _reports = [];
    public bool IsReal => false;
    public bool IsBusy => false;
    public IReadOnlyList<byte[]> Reports { get { lock (_reports) return _reports.Select(x => x.ToArray()).ToArray(); } }
    public Exception? NextError { get; set; }
    public Task SendAsync(DisplayCommand command, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (NextError is { } error) { NextError = null; throw error; }
        var bytes = DisplayEncoder.Encode(command);
        lock (_reports) _reports.Add(bytes);
        return Task.CompletedTask;
    }
    public ValueTask DisposeAsync() => ValueTask.CompletedTask;
}

public sealed record HidCandidate(string Path, ushort VendorId, ushort ProductId,
    ushort UsagePage, ushort Usage, ushort FeatureLength, bool HasReportId7);

public static class HidTargetPolicy
{
    // Full Windows HID interface path shape; a display name is never sufficient.
    public static bool MatchesIdentity(HidCandidate candidate) => candidate.VendorId == 0x1A2C &&
        candidate.ProductId == 0x4D84 && candidate.UsagePage == 0xFF01 && candidate.Usage == 1 &&
        System.Text.RegularExpressions.Regex.IsMatch(candidate.Path,
            @"^\\\\\?\\hid#vid_1a2c&pid_4d84&mi_01&col07#[^#]+#\{[0-9a-f-]{36}\}$",
            System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    public static HidCandidate Select(IReadOnlyList<HidCandidate> devices)
    {
        var matches = devices.Where(MatchesIdentity).ToArray();
        if (matches.Length != 1) throw new InvalidOperationException($"Esperada uma coleção validada; encontradas {matches.Length}.");
        var match = matches[0];
        if (match.FeatureLength != DisplayEncoder.ReportLength || !match.HasReportId7)
            throw new InvalidOperationException($"Capabilities incompatíveis: Feature={match.FeatureLength}, ID07={match.HasReportId7}. Sem tentativa 64/65.");
        return match;
    }
}
