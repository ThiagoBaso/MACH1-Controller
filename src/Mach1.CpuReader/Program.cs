using System.IO.Pipes;
using System.Security.Principal;
using System.Security.AccessControl;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;
using System.Text.Json;
using LibreHardwareMonitor.Hardware;
using Mach1.Core;
using Mach1.Sensors;

// Fixed, read-only endpoint: no input channel, arguments, HID, shell or writes to settings.
if (args.Length != 0 || !OperatingSystem.IsWindows()) return 2;
using var identity = WindowsIdentity.GetCurrent();
if (!new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator) || identity.User is null) return 3;
var name = "MACH1.CpuReader." + identity.User.Value;
try
{
    // CurrentUserOnly rejects clients at a different integrity level. Use an
    // explicit same-user read ACL and reject all remote pipe connections.
    var security = new PipeSecurity();
    security.SetSecurityDescriptorSddlForm($"O:BAG:BAD:P(A;;GA;;;SY)(A;;GA;;;BA)(A;;GR;;;{identity.User.Value})");
    var descriptor = security.GetSecurityDescriptorBinaryForm();
    var pinned = GCHandle.Alloc(descriptor, GCHandleType.Pinned);
    SafePipeHandle handle;
    try
    {
        var attributes = new Native.SecurityAttributes { Length = Marshal.SizeOf<Native.SecurityAttributes>(), Descriptor = pinned.AddrOfPinnedObject() };
        // OUTBOUND | OVERLAPPED | FIRST_PIPE_INSTANCE: fail closed if a pipe
        // with this name exists. Byte mode, reject remote, one instance.
        handle = Native.CreateNamedPipe(@"\\.\pipe\" + name, 0x40080002, 0x8, 1, 4096, 4096, 0, ref attributes);
        if (handle.IsInvalid) throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
    }
    finally { pinned.Free(); }
    await using var pipe = new NamedPipeServerStream(PipeDirection.Out, true, false, handle);
    using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(30));
    await pipe.WaitForConnectionAsync(deadline.Token);
    var computer = new Computer { IsCpuEnabled = true };
    try
    {
        computer.Open();
        while (pipe.IsConnected)
        {
            var rows = new List<SensorReading>();
            foreach (var cpu in computer.Hardware.Where(h => h.HardwareType == HardwareType.Cpu))
            {
                cpu.Update();
                foreach (var sensor in cpu.Sensors.Where(s => s.SensorType is SensorType.Temperature or SensorType.Power))
                    rows.Add(new(new("lhm:" + sensor.Identifier, "lhm:" + cpu.Identifier, cpu.Name,
                        sensor.Name, sensor.SensorType == SensorType.Power ? MetricKind.Power : MetricKind.Temperature, "LHM"), sensor.Value, DateTimeOffset.UtcNow));
            }
            var selected = CpuSensorFilter.Apply(rows);
            var reading = selected.Where(r => r.IsValid(DateTimeOffset.UtcNow, TimeSpan.FromSeconds(5))).ToArray();
            if (!CpuTelemetry.Valid(reading, DateTimeOffset.UtcNow)) reading = [];
            var bytes = JsonSerializer.SerializeToUtf8Bytes(reading);
            if (bytes.Length > 4096) return 4;
            await pipe.WriteAsync(BitConverter.GetBytes(bytes.Length));
            await pipe.WriteAsync(bytes); await pipe.FlushAsync();
            await Task.Delay(1000);
        }
    }
    finally { computer.Close(); }
}
catch (Exception ex) when (ex is IOException or OperationCanceledException) { }
return 0;

static class Native
{
    [StructLayout(LayoutKind.Sequential)] public struct SecurityAttributes { public int Length; public IntPtr Descriptor; [MarshalAs(UnmanagedType.Bool)] public bool Inherit; }
    [DllImport("kernel32.dll", EntryPoint = "CreateNamedPipeW", CharSet = CharSet.Unicode, SetLastError = true)]
    public static extern SafePipeHandle CreateNamedPipe(string name, uint openMode, uint pipeMode, uint instances, uint outBuffer, uint inBuffer, uint timeout, ref SecurityAttributes attributes);
}
