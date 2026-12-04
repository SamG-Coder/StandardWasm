// Stage 401's Capture launcher always installs a DOTNET_STARTUP_HOOKS assembly. Stage 757 records only the exit code,
// so its hook does nothing.
internal static class StartupHook
{
    public static void Initialize() { }
}
