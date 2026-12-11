using Microsoft.Win32;
using System.Security.Principal;

namespace Mach1.Desktop;

public static class WindowsIntegration
{
    public static bool IsAdministrator()
    {
        using var identity = WindowsIdentity.GetCurrent();
        return new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator);
    }

    public static void SetStartWithWindows(bool enable)
    {
        // Only called after a separate visible confirmation from the settings page.
        const string key = @"Software\Microsoft\Windows\CurrentVersion\Run";
        using var run = enable ? Registry.CurrentUser.CreateSubKey(key, true) : Registry.CurrentUser.OpenSubKey(key, true);
        if (enable)
        {
            var executable = Environment.ProcessPath ?? throw new InvalidOperationException("Executável não localizado.");
            run!.SetValue("MACH1DisplayController", $"\"{executable}\"", RegistryValueKind.String);
        }
        else run?.DeleteValue("MACH1DisplayController", false);
    }

    public static bool HasStartWithWindows()
    {
        using var run = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run");
        return run?.GetValue("MACH1DisplayController") is string;
    }
}
