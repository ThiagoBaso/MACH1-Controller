namespace Mach1.Application;

/// <summary>Structured local events. Callers pass event codes, never USB captures, paths or sensor identities.</summary>
public sealed class LocalLog(string directory)
{
    private readonly object _sync = new();
    public void Write(string eventCode, Exception? error = null)
    {
        try
        {
            lock (_sync)
            {
                Directory.CreateDirectory(directory);
                var path = Path.Combine(directory, "controller.log");
                if (File.Exists(path) && new FileInfo(path).Length > 1_048_576)
                {
                    for (var i = 3; i >= 1; i--)
                    {
                        var previous = i == 1 ? path : path + "." + (i - 1);
                        if (File.Exists(previous)) File.Move(previous, path + "." + i, true);
                    }
                }
                var safeCode = System.Text.RegularExpressions.Regex.Replace(eventCode, "[^A-Za-z0-9_.-]", "_");
                File.AppendAllText(path, $"{DateTimeOffset.UtcNow:O} {safeCode} {error?.GetType().Name} " +
                    (error is System.ComponentModel.Win32Exception native ? $"win32=0x{native.NativeErrorCode:X}" : "") + Environment.NewLine);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { /* Logging must not crash telemetry. */ }
    }
}
