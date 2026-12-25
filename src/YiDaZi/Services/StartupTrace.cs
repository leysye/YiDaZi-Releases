namespace YiDaZi.Services;

internal static class StartupTrace
{
    public static void Write(string phase)
    {
        var target = Environment.GetEnvironmentVariable("YIDAZI_STARTUP_TRACE");
        if (string.IsNullOrWhiteSpace(target))
        {
            return;
        }

        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(target) ?? ".");
            File.AppendAllText(
                target,
                $"{DateTimeOffset.Now:O} [{Environment.ProcessId}] {phase}{Environment.NewLine}");
        }
        catch
        {
            // Diagnostics must never prevent the application from starting.
        }
    }
}

