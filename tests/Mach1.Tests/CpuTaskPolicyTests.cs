using Mach1.Application;
using Xunit;

namespace Mach1.Tests;

public sealed class CpuTaskPolicyTests
{
    private const string Sid = "S-1-5-21-1-2-3-1001";
    private const string Path = @"C:\Program Files\MACH1DisplayController\CpuReader\Mach1.CpuReader.exe";
    private static string Xml(string path = Path, string args = "", string run = "HighestAvailable", string sid = Sid, string triggers = "", string extraAction = "") =>
        $"<Task xmlns=\"http://schemas.microsoft.com/windows/2004/02/mit/task\"><Principals><Principal><UserId>{sid}</UserId><LogonType>InteractiveToken</LogonType><RunLevel>{run}</RunLevel></Principal></Principals><Triggers>{triggers}</Triggers><Actions><Exec><Command>{path}</Command><Arguments>{args}</Arguments><WorkingDirectory>{System.IO.Path.GetDirectoryName(Path)}</WorkingDirectory></Exec>{extraAction}</Actions></Task>";

    [Fact]
    public void OnlyExpectedFixedExecutableForTheSameUserIsAccepted()
    {
        CpuTaskPolicy.ValidateDefinition(Xml(), Path, Sid);
        Assert.Throws<InvalidDataException>(() => CpuTaskPolicy.ValidateDefinition(Xml(path: @"C:\Users\attacker\evil.exe"), Path, Sid));
        Assert.Throws<InvalidDataException>(() => CpuTaskPolicy.ValidateDefinition(Xml(args: "--arbitrary"), Path, Sid));
        Assert.Throws<InvalidDataException>(() => CpuTaskPolicy.ValidateDefinition(Xml(run: "LeastPrivilege"), Path, Sid));
        Assert.Throws<InvalidDataException>(() => CpuTaskPolicy.ValidateDefinition(Xml(sid: "S-1-5-18"), Path, Sid));
        Assert.Throws<InvalidDataException>(() => CpuTaskPolicy.ValidateDefinition(Xml(triggers: "<LogonTrigger />"), Path, Sid));
        Assert.Throws<InvalidDataException>(() => CpuTaskPolicy.ValidateDefinition(Xml(extraAction: "<Exec><Command>cmd.exe</Command></Exec>"), Path, Sid));
        Assert.Throws<InvalidDataException>(() => CpuTaskPolicy.ValidateDefinition(Xml().Replace(System.IO.Path.GetDirectoryName(Path)!, @"C:\Users\user"), Path, Sid));
    }

    [Fact]
    public void TaskOwnerAndWriteRightsMustBeAdministrative()
    {
        if (!OperatingSystem.IsWindows()) return;
        CpuTaskPolicy.ValidateSecurity($"O:BAG:BAD:P(A;;FA;;;SY)(A;;FA;;;BA)(A;;FRFX;;;{Sid})");
        Assert.Throws<InvalidDataException>(() => CpuTaskPolicy.ValidateSecurity($"O:{Sid}G:BAD:P(A;;FA;;;SY)(A;;FRFX;;;{Sid})"));
        Assert.Throws<InvalidDataException>(() => CpuTaskPolicy.ValidateSecurity($"O:BAG:BAD:P(A;;FA;;;SY)(A;;FA;;;BA)(A;;GA;;;{Sid})"));
    }
}
