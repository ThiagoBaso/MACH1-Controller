namespace Mach1.Application;

public static class StartupPolicy
{
    // Legacy fault markers no longer permanently disable the user's normal startup.
    public static bool MayOpenDisplay(bool offlineTest, bool invalidConfiguration) =>
        !offlineTest && !invalidConfiguration;
}
