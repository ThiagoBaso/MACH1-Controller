using System.Runtime.InteropServices;
using System.Text;
using Mach1.Core;

namespace Mach1.Sensors;

internal sealed class NvidiaSensors : IDisposable
{
    private bool _open;
    public NvidiaSensors() { Check(Native.nvmlInit_v2()); _open = true; }
    public IReadOnlyList<SensorReading> Read()
    {
        Check(Native.nvmlDeviceGetCount_v2(out var count));
        var rows = new List<SensorReading>();
        for (uint index = 0; index < count; index++)
        {
            Check(Native.nvmlDeviceGetHandleByIndex_v2(index, out var handle));
            var name = new StringBuilder(96);
            Check(Native.nvmlDeviceGetName(handle, name, (uint)name.Capacity));
            var uuid = new StringBuilder(96);
            var hasUuid = Native.nvmlDeviceGetUUID(handle, uuid, (uint)uuid.Capacity) == 0 && uuid.Length > 0;
            var pci = new PciInfo();
            var hasPci = Native.nvmlDeviceGetPciInfo_v3(handle, ref pci) == 0 && !string.IsNullOrWhiteSpace(pci.BusId);
            if (!hasUuid && !hasPci) continue; // Never persist the enumeration index or a display name.
            var id = hasUuid ? "nvml:uuid:" + uuid : "nvml:pci:" + pci.BusId;
            Add(MetricKind.Temperature, "GPU Core", Native.nvmlDeviceGetTemperature(handle, 0, out var temperature), temperature);
            Add(MetricKind.Power, "GPU Power", Native.nvmlDeviceGetPowerUsage(handle, out var milliwatts), milliwatts / 1000.0);
            var utilizationStatus = Native.nvmlDeviceGetUtilizationRates(handle, out var utilization);
            Add(MetricKind.Load, "GPU Load", utilizationStatus, utilization.Gpu);
            void Add(MetricKind kind, string label, int status, double value) => rows.Add(new(
                new($"{id}:{kind}", id, name.ToString(), label, kind, "NVML", hasPci ? pci.BusId : null),
                status == 0 ? value : null, DateTimeOffset.UtcNow, status == 0 ? null : $"NVML status {status}"));
        }
        return rows;
    }
    public void Dispose() { if (_open) { Native.nvmlShutdown(); _open = false; } }
    private static void Check(int status) { if (status != 0) throw new InvalidOperationException($"NVML status {status}"); }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Ansi)]
    private struct PciInfo
    {
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 16)] public string BusIdLegacy;
        public uint Domain, Bus, Device, PciDeviceId, PciSubSystemId;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string BusId;
    }
    [StructLayout(LayoutKind.Sequential)]
    private struct Utilization { public uint Gpu, Memory; }

    private static class Native
    {
        // System32 lookup prevents a DLL planted in the working directory from being loaded.
        private const string Dll = "nvml.dll";
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] [DefaultDllImportSearchPaths(DllImportSearchPath.System32)] public static extern int nvmlInit_v2();
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] [DefaultDllImportSearchPaths(DllImportSearchPath.System32)] public static extern int nvmlShutdown();
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] [DefaultDllImportSearchPaths(DllImportSearchPath.System32)] public static extern int nvmlDeviceGetCount_v2(out uint count);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] [DefaultDllImportSearchPaths(DllImportSearchPath.System32)] public static extern int nvmlDeviceGetHandleByIndex_v2(uint index, out IntPtr handle);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, CharSet = CharSet.Ansi)] [DefaultDllImportSearchPaths(DllImportSearchPath.System32)] public static extern int nvmlDeviceGetName(IntPtr device, StringBuilder name, uint length);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl, CharSet = CharSet.Ansi)] [DefaultDllImportSearchPaths(DllImportSearchPath.System32)] public static extern int nvmlDeviceGetUUID(IntPtr device, StringBuilder uuid, uint length);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] [DefaultDllImportSearchPaths(DllImportSearchPath.System32)] public static extern int nvmlDeviceGetPciInfo_v3(IntPtr device, ref PciInfo pci);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] [DefaultDllImportSearchPaths(DllImportSearchPath.System32)] public static extern int nvmlDeviceGetTemperature(IntPtr device, uint sensor, out uint temperature);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] [DefaultDllImportSearchPaths(DllImportSearchPath.System32)] public static extern int nvmlDeviceGetPowerUsage(IntPtr device, out uint power);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] [DefaultDllImportSearchPaths(DllImportSearchPath.System32)] public static extern int nvmlDeviceGetUtilizationRates(IntPtr device, out Utilization utilization);
    }
}
