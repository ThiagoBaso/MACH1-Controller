using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;
using Mach1.Core;

namespace Mach1.Hid;

/// <summary>Explicitly invoked read-only discovery. No SetFeature/GetFeature is used here.</summary>
public static class WindowsHidDiscovery
{
    public static IReadOnlyList<HidCandidate> Discover()
    {
        if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException();
        Native.HidD_GetHidGuid(out var guid);
        var set = Native.SetupDiGetClassDevs(ref guid, null, IntPtr.Zero, 0x12);
        if (set == new IntPtr(-1)) throw new Win32Exception(Marshal.GetLastWin32Error());
        try
        {
            var candidates = new List<HidCandidate>();
            for (uint index = 0; ; index++)
            {
                var data = new InterfaceData { Size = Marshal.SizeOf<InterfaceData>() };
                if (!Native.SetupDiEnumDeviceInterfaces(set, IntPtr.Zero, ref guid, index, ref data))
                {
                    var error = Marshal.GetLastWin32Error();
                    if (error == 259) break;
                    throw new Win32Exception(error);
                }
                Native.SetupDiGetDeviceInterfaceDetail(set, ref data, IntPtr.Zero, 0, out var size, IntPtr.Zero);
                if (size is < 8 or > 65536) throw new InvalidOperationException("Tamanho de caminho HID inválido.");
                var buffer = Marshal.AllocHGlobal((int)size);
                try
                {
                    Marshal.WriteInt32(buffer, IntPtr.Size == 8 ? 8 : 6);
                    if (!Native.SetupDiGetDeviceInterfaceDetail(set, ref data, buffer, size, out _, IntPtr.Zero))
                        throw new Win32Exception(Marshal.GetLastWin32Error());
                    var path = Marshal.PtrToStringUni(buffer + 4) ?? "";
                    // Filter path before opening anything, even with zero desired access.
                    if (!LooksLikeTargetPath(path)) continue;
                    using var handle = Native.CreateFile(path, 0, 3, IntPtr.Zero, 3, 0, IntPtr.Zero);
                    if (handle.IsInvalid) throw new Win32Exception(Marshal.GetLastWin32Error());
                    candidates.Add(Inspect(handle, path));
                }
                finally { Marshal.FreeHGlobal(buffer); }
            }
            return candidates;
        }
        finally { Native.SetupDiDestroyDeviceInfoList(set); }
    }

    internal static bool LooksLikeTargetPath(string path) => HidTargetPolicy.MatchesIdentity(
        new(path, 0x1A2C, 0x4D84, 0xFF01, 1, 0, false));

    internal static HidCandidate Inspect(SafeFileHandle handle, string path)
    {
        var attributes = new Attributes { Size = Marshal.SizeOf<Attributes>() };
        if (!Native.HidD_GetAttributes(handle, ref attributes)) throw new Win32Exception(Marshal.GetLastWin32Error());
        if (!Native.HidD_GetPreparsedData(handle, out var preparsed)) throw new Win32Exception(Marshal.GetLastWin32Error());
        try
        {
            if (Native.HidP_GetCaps(preparsed, out var caps) != 0x00110000)
                throw new InvalidOperationException("Descritor HID inválido.");
            var reportId7 = caps.FeatureLength == 64 &&
                Native.HidP_InitializeReportForID(2, 7, preparsed, new byte[64], 64) == 0x00110000;
            return new(path, attributes.VendorId, attributes.ProductId, caps.UsagePage, caps.Usage, caps.FeatureLength, reportId7);
        }
        finally { Native.HidD_FreePreparsedData(preparsed); }
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct InterfaceData { public int Size; public Guid Guid; public uint Flags; public UIntPtr Reserved; }
    [StructLayout(LayoutKind.Sequential)]
    internal struct Attributes { public int Size; public ushort VendorId, ProductId, Version; }
    [StructLayout(LayoutKind.Sequential)]
    internal struct Caps
    {
        public ushort Usage, UsagePage, InputLength, OutputLength, FeatureLength;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 17)] public ushort[] Reserved;
        public ushort LinkNodes, InputButtonCaps, InputValueCaps, InputDataIndices,
            OutputButtonCaps, OutputValueCaps, OutputDataIndices, FeatureButtonCaps, FeatureValueCaps, FeatureDataIndices;
    }

    internal static class Native
    {
        [DllImport("hid.dll")] internal static extern void HidD_GetHidGuid(out Guid guid);
        [DllImport("hid.dll", SetLastError = true)] [return: MarshalAs(UnmanagedType.U1)] internal static extern bool HidD_GetAttributes(SafeFileHandle handle, ref Attributes attributes);
        [DllImport("hid.dll", SetLastError = true)] [return: MarshalAs(UnmanagedType.U1)] internal static extern bool HidD_GetPreparsedData(SafeFileHandle handle, out IntPtr data);
        [DllImport("hid.dll")] [return: MarshalAs(UnmanagedType.U1)] internal static extern bool HidD_FreePreparsedData(IntPtr data);
        [DllImport("hid.dll")] internal static extern int HidP_GetCaps(IntPtr data, out Caps caps);
        [DllImport("hid.dll")] internal static extern int HidP_InitializeReportForID(int reportType, byte reportId, IntPtr data, [Out] byte[] report, uint length);
        [DllImport("hid.dll", SetLastError = true)] [return: MarshalAs(UnmanagedType.U1)] internal static extern bool HidD_SetFeature(SafeFileHandle handle, byte[] report, int length);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] internal static extern SafeFileHandle CreateFile(string name, uint access, uint share, IntPtr security, uint creation, uint flags, IntPtr template);
        [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)] internal static extern IntPtr SetupDiGetClassDevs(ref Guid guid, string? enumerator, IntPtr parent, uint flags);
        [DllImport("setupapi.dll", SetLastError = true)] [return: MarshalAs(UnmanagedType.Bool)] internal static extern bool SetupDiEnumDeviceInterfaces(IntPtr set, IntPtr info, ref Guid guid, uint index, ref InterfaceData data);
        [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)] [return: MarshalAs(UnmanagedType.Bool)] internal static extern bool SetupDiGetDeviceInterfaceDetail(IntPtr set, ref InterfaceData data, IntPtr detail, uint size, out uint required, IntPtr info);
        [DllImport("setupapi.dll", SetLastError = true)] [return: MarshalAs(UnmanagedType.Bool)] internal static extern bool SetupDiDestroyDeviceInfoList(IntPtr set);
    }
}

public static class Mach1ConflictDetector
{
    public static bool IsConflictProcessName(string name) =>
        name.Equals("DeviceDriver", StringComparison.OrdinalIgnoreCase) ||
        (name.Contains("mach1", StringComparison.OrdinalIgnoreCase) &&
         !name.Equals("Mach1.CpuReader", StringComparison.OrdinalIgnoreCase) &&
         !name.StartsWith("Mach1.Desktop", StringComparison.OrdinalIgnoreCase) &&
         !name.StartsWith("Mach1.Tests", StringComparison.OrdinalIgnoreCase));

    public static IReadOnlyList<string> Find()
    {
        var names = new List<string>();
        foreach (var process in Process.GetProcesses())
        {
            using (process)
            {
                try
                {
                    var name = process.ProcessName;
                    if (IsConflictProcessName(name)) names.Add(name);
                }
                catch (Exception ex) when (ex is Win32Exception or InvalidOperationException) { }
            }
        }
        return names;
    }
    public static void ThrowIfConflict()
    {
        if (Find().Count > 0) throw new InvalidOperationException("MACH1 DIG ou processo conhecido ativo. Feche-o manualmente, inclusive na bandeja.");
    }
}

/// <summary>Created only by a confirmed UI action. Synchronous driver call stays off the WPF thread.</summary>
public sealed class WindowsHidTransport : IHidTransport
{
    private Task? _pending;
    private volatile bool _retired;
    public bool IsReal => true;
    public bool IsBusy => _pending is { IsCompleted: false };

    public async Task SendAsync(DisplayCommand command, CancellationToken cancellationToken)
    {
        if (_retired) throw new InvalidOperationException("Transporte desativado; aguarde a reconexão.");
        if (IsBusy) throw new InvalidOperationException("Chamada HID pendente.");
        var report = DisplayEncoder.Encode(command);
        cancellationToken.ThrowIfCancellationRequested();
        var operationCancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var operationToken = operationCancellation.Token;
        _pending = Task.Run(() =>
        {
            operationToken.ThrowIfCancellationRequested();
            Mach1ConflictDetector.ThrowIfConflict();
            var selected = HidTargetPolicy.Select(WindowsHidDiscovery.Discover());
            operationToken.ThrowIfCancellationRequested();
            using var handle = WindowsHidDiscovery.Native.CreateFile(selected.Path, 0xC0000000, 0, IntPtr.Zero, 3, 0, IntPtr.Zero);
            if (handle.IsInvalid) throw new Win32Exception(Marshal.GetLastWin32Error());
            // Revalidate the opened object, guarding against replacement between discovery and open.
            var opened = WindowsHidDiscovery.Inspect(handle, selected.Path);
            HidTargetPolicy.Select([opened]);
            Mach1ConflictDetector.ThrowIfConflict();
            operationToken.ThrowIfCancellationRequested();
            if (_retired) throw new InvalidOperationException("Autorização do transporte revogada.");
            if (!WindowsHidDiscovery.Native.HidD_SetFeature(handle, report, report.Length))
                throw new Win32Exception(Marshal.GetLastWin32Error());
        }, CancellationToken.None);
        // Observe a late native exception without keeping handles or the UI blocked.
        _ = _pending.ContinueWith(t => _ = t.Exception, CancellationToken.None,
            TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
        try { await _pending.WaitAsync(TimeSpan.FromSeconds(3), cancellationToken).ConfigureAwait(false); }
        catch { operationCancellation.Cancel(); throw; }
        finally
        {
            // The worker may still be inside a driver. Keep its token source alive until it exits.
            _ = _pending.ContinueWith(_ => operationCancellation.Dispose(), CancellationToken.None,
                TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
        }
    }

    public ValueTask DisposeAsync() { _retired = true; return ValueTask.CompletedTask; }
}
