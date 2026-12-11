using System.Security.Principal;
using Microsoft.Win32;

namespace Mach1.Sensors;

/// <summary>Metadata only: never opens the kernel device, installs/starts a service, or elevates.</summary>
public static class CpuAccessDiagnostics
{
    public static string DescribeMissingTemperature()
    {
        if (!OperatingSystem.IsWindows()) return "CPU sem leitura nesta plataforma.";
        try
        {
            using var identity = WindowsIdentity.GetCurrent();
            var elevated = new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator);
            using var service = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services\PawnIO");
            return Explain(service is not null, elevated);
        }
        catch (System.Security.SecurityException) { return "CPU sem leitura; não foi possível consultar as permissões/registro do PawnIO."; }
        catch (UnauthorizedAccessException) { return "CPU sem leitura; acesso ao diagnóstico de permissões negado."; }
    }

    public static string Explain(bool driverRegistered, bool elevated) =>
        "LHM não forneceu temperatura da CPU. " +
        (driverRegistered ? "PawnIO cadastrado" : "PawnIO não localizado no registro de serviços") + " · " +
        (elevated ? "processo elevado. Verifique acesso ao driver e compatibilidade da CPU." :
            "processo sem elevação. Pode haver restrição de acesso ao driver; isso ainda precisa ser confirmado.") +
        " Nenhuma instalação ou alteração de permissões foi realizada. Perfis de GPU podem ser usados independentemente.";
}
