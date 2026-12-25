namespace YiDaZi.Services;

public static class StartupOptions
{
    public const string BackgroundArgument = "--background";

    public static bool IsBackgroundLaunch(IEnumerable<string> arguments)
    {
        return arguments.Any(argument => string.Equals(
            argument,
            BackgroundArgument,
            StringComparison.OrdinalIgnoreCase));
    }
}
