namespace YiDaZi.Services;

public static class ProcessNameUtility
{
    private static readonly HashSet<string> ScreenshotToolProcesses =
        new(StringComparer.OrdinalIgnoreCase)
        {
            "SnippingTool",
            "ScreenClippingHost",
            "ScreenSketch",
            "Snipaste",
            "PixPin",
            "Greenshot",
            "ShareX",
            "FSCapture",
            "FastStoneCapture"
        };

    public static string Normalize(string processName)
    {
        var trimmed = processName.Trim();
        return Path.GetFileNameWithoutExtension(trimmed);
    }

    public static bool IsExcluded(IEnumerable<string> excludedProcesses, string processName)
    {
        var normalized = Normalize(processName);
        return excludedProcesses.Any(excluded =>
            string.Equals(
                Normalize(excluded),
                normalized,
                StringComparison.OrdinalIgnoreCase));
    }

    public static bool IsScreenshotTool(string? processName)
    {
        if (string.IsNullOrWhiteSpace(processName))
        {
            return false;
        }

        return ScreenshotToolProcesses.Contains(Normalize(processName));
    }

    public static IReadOnlyList<string> Parse(string text)
    {
        return text
            .Split(
                [',', ';', '\r', '\n'],
                StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(Normalize)
            .Where(value => !string.IsNullOrWhiteSpace(value))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(value => value, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }
}
