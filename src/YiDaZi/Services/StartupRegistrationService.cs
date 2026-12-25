namespace YiDaZi.Services;

public sealed class StartupRegistrationService
{
    public const string ShortcutFileName = "译搭子.lnk";

    private readonly string _startupDirectory;
    private readonly string? _executablePath;

    public StartupRegistrationService(
        string? startupDirectory = null,
        string? executablePath = null)
    {
        _startupDirectory = string.IsNullOrWhiteSpace(startupDirectory)
            ? Environment.GetFolderPath(Environment.SpecialFolder.Startup)
            : Path.GetFullPath(startupDirectory);
        _executablePath = executablePath;
    }

    public string StartupShortcutPath =>
        Path.Combine(
            _startupDirectory,
            ShortcutFileName);

    public bool Apply(bool enabled, out string? errorMessage)
    {
        errorMessage = null;
        try
        {
            if (!enabled)
            {
                if (File.Exists(StartupShortcutPath))
                {
                    File.Delete(StartupShortcutPath);
                }

                return true;
            }

            var executable = _executablePath ?? Environment.ProcessPath;
            if (string.IsNullOrWhiteSpace(executable) ||
                !File.Exists(executable))
            {
                errorMessage = "无法确定当前译搭子可执行文件路径。";
                return false;
            }

            var shellType = Type.GetTypeFromProgID("WScript.Shell");
            if (shellType is null)
            {
                errorMessage = "当前系统不支持创建启动快捷方式。";
                return false;
            }

            dynamic shell = Activator.CreateInstance(shellType)!;
            Directory.CreateDirectory(_startupDirectory);
            var workingDirectory = Path.GetDirectoryName(executable) ?? string.Empty;
            if (File.Exists(StartupShortcutPath))
            {
                try
                {
                    dynamic existing = shell.CreateShortcut(StartupShortcutPath);
                    if (PathsEqual(existing.TargetPath as string, executable) &&
                        string.Equals(
                            existing.Arguments as string,
                            StartupOptions.BackgroundArgument,
                            StringComparison.OrdinalIgnoreCase) &&
                        PathsEqual(existing.WorkingDirectory as string, workingDirectory))
                    {
                        StartupTrace.Write("Startup shortcut unchanged");
                        return true;
                    }
                }
                catch
                {
                    // A damaged or locked shortcut is replaced below when possible.
                }
            }

            var temporaryShortcut = Path.Combine(
                _startupDirectory,
                $".译搭子-{Guid.NewGuid():N}.lnk");
            try
            {
                dynamic shortcut = shell.CreateShortcut(temporaryShortcut);
                shortcut.TargetPath = executable;
                shortcut.Arguments = StartupOptions.BackgroundArgument;
                shortcut.WorkingDirectory = workingDirectory;
                shortcut.IconLocation = $"{executable},0";
                shortcut.Description = "译搭子便携版 - 开机后台启动";
                shortcut.Save();
                File.Move(temporaryShortcut, StartupShortcutPath, overwrite: true);
                StartupTrace.Write("Startup shortcut updated");
            }
            finally
            {
                if (File.Exists(temporaryShortcut))
                {
                    File.Delete(temporaryShortcut);
                }
            }
            return true;
        }
        catch (Exception exception)
        {
            errorMessage = exception.Message;
            return false;
        }
    }

    private static bool PathsEqual(string? left, string? right)
    {
        if (string.IsNullOrWhiteSpace(left) || string.IsNullOrWhiteSpace(right))
        {
            return false;
        }

        try
        {
            var leftPath = Path.GetFullPath(left.Trim().Trim('"'));
            var rightPath = Path.GetFullPath(right.Trim().Trim('"'));
            return string.Equals(leftPath, rightPath, StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception exception) when (
            exception is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return false;
        }
    }
}
