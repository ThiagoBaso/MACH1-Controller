using System.Diagnostics;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Security.AccessControl;
using System.Text;
using System.Text.Json;
using Mach1.Application;
using Mach1.Core;
using Microsoft.Win32.SafeHandles;

namespace Mach1.Desktop;

internal interface ICpuSensorReader : IAsyncDisposable { SensorReading? Current { get; } }

/// <summary>Reads only from the elevated fixed executable installed in protected Program Files.</summary>
internal sealed class TaskCpuSensorReader : ICpuSensorReader
{
    public const string TaskName = "MACH1DisplayControllerCpuReader";
    public static string ReaderPath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "MACH1DisplayController", "CpuReader", "Mach1.CpuReader.exe");
    private readonly NamedPipeClientStream _pipe;
    private readonly CancellationTokenSource _stop = new();
    private readonly Task _reader;
    private readonly object _gate = new();
    private SensorReading? _last;
    public SensorReading? Current { get { lock (_gate) return _last; } }
    private TaskCpuSensorReader(NamedPipeClientStream pipe) { _pipe = pipe; _reader = ReadAsync(); }

    public static async Task<TaskCpuSensorReader> StartAsync(CancellationToken token)
    {
        if (!File.Exists(ReaderPath)) throw new InvalidOperationException("Leitor de CPU instalado não encontrado.");
        await Task.Run(VerifyReaderFiles, token);
        using var identity = WindowsIdentity.GetCurrent();
        var sid = identity.User?.Value ?? throw new InvalidOperationException("Usuário Windows não identificado.");
        await VerifyTaskAsync(sid, token);
        var start = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "schtasks.exe"))
        { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
        start.ArgumentList.Add("/run"); start.ArgumentList.Add("/tn"); start.ArgumentList.Add(TaskName);
        using var command = Process.Start(start) ?? throw new InvalidOperationException("Agendador indisponível.");
        var stdout = command.StandardOutput.ReadToEndAsync(); var stderr = command.StandardError.ReadToEndAsync();
        await command.WaitForExitAsync(token).WaitAsync(TimeSpan.FromSeconds(10), token); await stdout; await stderr;
        if (command.ExitCode != 0) throw new InvalidOperationException("Tarefa de leitura da CPU indisponível.");
        // Server elevation differs from the UI; verify the protected server image
        // explicitly before accepting any bytes rather than requiring equal integrity.
        var pipe = new NamedPipeClientStream(".", "MACH1.CpuReader." + sid, PipeDirection.In, PipeOptions.Asynchronous);
        try
        {
            await pipe.ConnectAsync(10000, token);
            if (!Native.GetNamedPipeServerProcessId(pipe.SafePipeHandle, out var pid)) throw new InvalidOperationException("Identidade do leitor de CPU indisponível.");
            using var handle = Native.OpenProcess(0x1000, false, pid);
            var image = new StringBuilder(32768); var size = (uint)image.Capacity;
            if (handle.IsInvalid || !Native.QueryFullProcessImageName(handle, 0, image, ref size) ||
                !string.Equals(Path.GetFullPath(image.ToString()), Path.GetFullPath(ReaderPath), StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Origem da leitura de CPU não confiável.");
            return new TaskCpuSensorReader(pipe);
        }
        catch { pipe.Dispose(); throw; }
    }

    private static void VerifyReaderFiles()
    {
        var directory = new DirectoryInfo(Path.GetDirectoryName(ReaderPath)!);
        var root = directory.Parent ?? throw new InvalidDataException("Diretório do leitor inválido.");
        void Verify(FileSystemInfo entry)
        {
            if ((entry.Attributes & FileAttributes.ReparsePoint) != 0) throw new InvalidDataException("Links não são permitidos no leitor de CPU.");
            FileSystemSecurity acl = entry is DirectoryInfo folder ? folder.GetAccessControl(AccessControlSections.Owner | AccessControlSections.Access) :
                ((FileInfo)entry).GetAccessControl(AccessControlSections.Owner | AccessControlSections.Access);
            CpuTaskPolicy.ValidateSecurity(acl.GetSecurityDescriptorSddlForm(AccessControlSections.Owner | AccessControlSections.Access));
        }
        Verify(root); Verify(directory);
        var pending = new Stack<DirectoryInfo>(); pending.Push(directory); var count = 0;
        while (pending.Count > 0)
            foreach (var entry in pending.Pop().EnumerateFileSystemInfos())
            {
                if (++count > 10000) throw new InvalidDataException("Quantidade de arquivos do leitor fora do limite.");
                Verify(entry);
                if (entry is DirectoryInfo subdirectory) pending.Push(subdirectory);
            }
    }

    private static async Task VerifyTaskAsync(string sid, CancellationToken token)
    {
        var start = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "schtasks.exe"))
        { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
        start.ArgumentList.Add("/query"); start.ArgumentList.Add("/tn"); start.ArgumentList.Add(TaskName); start.ArgumentList.Add("/xml");
        using var query = Process.Start(start) ?? throw new InvalidOperationException("Agendador indisponível.");
        var output = query.StandardOutput.ReadToEndAsync(); var error = query.StandardError.ReadToEndAsync();
        await query.WaitForExitAsync(token).WaitAsync(TimeSpan.FromSeconds(10), token); var xml = await output; await error;
        if (query.ExitCode != 0) throw new InvalidOperationException("Tarefa de CPU não instalada.");
        CpuTaskPolicy.ValidateDefinition(xml, ReaderPath, sid);
        // A standard user may start the fixed task but must not be able to modify it.
        dynamic scheduler = Activator.CreateInstance(Type.GetTypeFromProgID("Schedule.Service")!)!;
        scheduler.Connect(); dynamic folder = scheduler.GetFolder("\\"); dynamic task = folder.GetTask(TaskName);
        string sddl = task.GetSecurityDescriptor(7);
        CpuTaskPolicy.ValidateSecurity(sddl);
    }

    private async Task ReadAsync()
    {
        try
        {
            var size = new byte[4];
            while (!_stop.IsCancellationRequested)
            {
                await _pipe.ReadExactlyAsync(size, _stop.Token); var count = BitConverter.ToInt32(size);
                if (count is < 1 or > 4096) throw new InvalidDataException();
                var data = new byte[count]; await _pipe.ReadExactlyAsync(data, _stop.Token);
                var reading = JsonSerializer.Deserialize<SensorReading>(data);
                if (reading is not null && (reading.Sensor.Source != "LHM" || reading.Sensor.Kind != MetricKind.Temperature ||
                    !reading.Sensor.Id.StartsWith("lhm:/", StringComparison.Ordinal) || !reading.IsValid(DateTimeOffset.UtcNow, TimeSpan.FromSeconds(5))))
                    throw new InvalidDataException();
                lock (_gate) _last = reading;
            }
        }
        catch (Exception ex) when (ex is IOException or OperationCanceledException or JsonException or ObjectDisposedException or InvalidDataException) { lock (_gate) _last = null; }
    }
    public async ValueTask DisposeAsync() { _stop.Cancel(); _pipe.Dispose(); await _reader; _stop.Dispose(); }

    private static class Native
    {
        [DllImport("kernel32.dll", SetLastError = true)] [return: MarshalAs(UnmanagedType.Bool)] public static extern bool GetNamedPipeServerProcessId(SafePipeHandle pipe, out uint id);
        [DllImport("kernel32.dll", SetLastError = true)] public static extern SafeProcessHandle OpenProcess(uint access, [MarshalAs(UnmanagedType.Bool)] bool inherit, uint pid);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] [return: MarshalAs(UnmanagedType.Bool)] public static extern bool QueryFullProcessImageName(SafeProcessHandle process, uint flags, StringBuilder name, ref uint size);
    }
}
