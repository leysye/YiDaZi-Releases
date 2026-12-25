using System.IO;

namespace YiDaZi.Services;

internal static class LocalFileRecovery
{
    public static string? Quarantine(string filePath)
    {
        if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath))
        {
            return null;
        }

        try
        {
            var target =
                $"{filePath}.corrupt-{DateTimeOffset.Now:yyyyMMdd-HHmmss}";
            if (File.Exists(target))
            {
                target += "-" + Guid.NewGuid().ToString("N")[..8];
            }
            File.Move(filePath, target);
            return target;
        }
        catch (Exception exception) when (
            exception is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return null;
        }
    }
}
