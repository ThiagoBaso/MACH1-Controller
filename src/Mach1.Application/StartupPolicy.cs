namespace Mach1.Application;

public static class StartupPolicy
{
    // The user's explicit request permits normal startup, but tests, bad config,
    // and a persisted fatal error must never create a real transport.
    public static bool MayOpenDisplay(bool offlineTest, bool invalidConfiguration, bool fatalErrorPending) =>
        !offlineTest && !invalidConfiguration && !fatalErrorPending;
}
