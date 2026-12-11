using System.Security.AccessControl;
using System.Xml.Linq;

namespace Mach1.Application;

public static class CpuTaskPolicy
{
    public static void ValidateDefinition(string xml, string expectedPath, string userSid)
    {
        var doc = XDocument.Parse(xml); XNamespace ns = "http://schemas.microsoft.com/windows/2004/02/mit/task";
        var actions = doc.Root?.Element(ns + "Actions")?.Elements().ToArray() ?? [];
        var principal = doc.Descendants(ns + "Principal").SingleOrDefault();
        var exec = actions.Length == 1 && actions[0].Name == ns + "Exec" ? actions[0] : null;
        if (exec is null || !string.Equals(exec.Element(ns + "Command")?.Value, expectedPath, StringComparison.OrdinalIgnoreCase) ||
            !string.IsNullOrWhiteSpace(exec.Element(ns + "Arguments")?.Value) ||
            !string.Equals(exec.Element(ns + "WorkingDirectory")?.Value, System.IO.Path.GetDirectoryName(expectedPath), StringComparison.OrdinalIgnoreCase) ||
            principal?.Element(ns + "UserId")?.Value != userSid || principal.Element(ns + "RunLevel")?.Value != "HighestAvailable" ||
            principal.Element(ns + "LogonType")?.Value != "InteractiveToken" || doc.Descendants(ns + "Triggers").Elements().Any())
            throw new InvalidDataException("A tarefa de CPU não corresponde à configuração aprovada.");
    }

    public static void ValidateSecurity(string sddl)
    {
        if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException();
        var descriptor = new RawSecurityDescriptor(sddl);
        if (descriptor.Owner?.Value is not ("S-1-5-32-544" or "S-1-5-18") || descriptor.DiscretionaryAcl is null)
            throw new InvalidDataException("A proteção da tarefa de CPU é incompatível.");
        const int dangerous = 0x2 | 0x4 | 0x10 | 0x40 | 0x100 | 0x10000 | 0x40000 | 0x80000 | 0x10000000 | 0x40000000;
        foreach (GenericAce raw in descriptor.DiscretionaryAcl)
        {
            if (raw is not QualifiedAce ace) throw new InvalidDataException("Regra de acesso desconhecida no leitor de CPU.");
            if (ace.AceQualifier == AceQualifier.AccessAllowed &&
                ace.SecurityIdentifier.Value is not ("S-1-5-32-544" or "S-1-5-18") && (ace.AccessMask & dangerous) != 0)
                throw new InvalidDataException("O leitor de CPU pode ser alterado por usuário sem elevação.");
        }
    }
}
