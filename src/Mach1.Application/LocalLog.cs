namespace Mach1.Application;

/// <summary>Local diagnostic details and stack traces, without raw USB reports. Export is separate.</summary>
public sealed class LocalLog(string directory)
{
    private readonly object _sync = new();
    private static string Redact(string text)
    {
        var paths = System.Text.RegularExpressions.Regex.Replace(text,
            @"(?i)(?:[A-Z]:\\|\\\\)[^\r\n""<>|]*", "[caminho omitido]");
        return System.Text.RegularExpressions.Regex.Replace(paths,
            @"\b(?:[0-9A-Fa-f]{2}[- :]){7,}[0-9A-Fa-f]{2}\b", "[bytes omitidos]");
    }
    private static string? FindNativeCode(Exception error)
    {
        for (Exception? current = error; current is not null; current = current.InnerException)
            if (current is System.ComponentModel.Win32Exception native) return $"0x{native.NativeErrorCode:X}";
        return null;
    }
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
                var detail = error is null ? "" : System.Text.Json.JsonSerializer.Serialize(new
                {
                    type = error.GetType().FullName,
                    message = Redact(error.Message),
                    hresult = $"0x{error.HResult:X8}",
                    win32 = FindNativeCode(error),
                    exception = Redact(error.ToString())
                });
                File.AppendAllText(path, $"{DateTimeOffset.UtcNow:O} {safeCode} {detail}" + Environment.NewLine);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { /* Logging must not crash telemetry. */ }
    }
}
