using System.IO;
using System.Security;
using System.Text;
using System.Text.Json;
using Microsoft.Win32;

namespace YiDaZi.Services;

public sealed class AppPaths
{
    private static readonly JsonSerializerOptions BootstrapJsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    private AppPaths(string rootDirectory, string dataRootSource)
    {
        RootDirectory = rootDirectory;
        DataRootSource = dataRootSource;
    }

    public string RootDirectory { get; }

    public string DataRootSource { get; }

    public string SettingsFile => Path.Combine(RootDirectory, "settings.json");

    public string HistoryFile => Path.Combine(RootDirectory, "history.json");

    public string LogsDirectory => Path.Combine(RootDirectory, "logs");

    public string OfflinePacksDirectory => Path.Combine(RootDirectory, "offline-packs");

    public static AppPaths Create(
        string? bootstrapFile = null,
        string? fallbackDataDirectory = null)
    {
        var overrideDirectory = Environment.GetEnvironmentVariable("YIDAZI_TEST_DATA_DIR");
        var localDataDirectory = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "YiDaZi");
        var fallbackRoot = string.IsNullOrWhiteSpace(fallbackDataDirectory)
            ? localDataDirectory
            : Path.GetFullPath(fallbackDataDirectory);
        string root;
        string dataRootSource;
        if (!string.IsNullOrWhiteSpace(overrideDirectory))
        {
            root = Path.GetFullPath(overrideDirectory);
            dataRootSource = "YIDAZI_TEST_DATA_DIR";
        }
        else if (!string.IsNullOrWhiteSpace(bootstrapFile))
        {
            var resolvedBootstrapFile = Path.GetFullPath(bootstrapFile);
            root = ReadConfiguredRoot(resolvedBootstrapFile) ?? fallbackRoot;
            dataRootSource = resolvedBootstrapFile;
        }
        else
        {
            root = ReadRegistryRoot(out dataRootSource) ?? fallbackRoot;
        }

        try
        {
            Directory.CreateDirectory(root);
        }
        catch (Exception exception) when (
            exception is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            throw new IOException(
                $"无法使用应用数据目录“{root}”。请确认盘符已连接、目录可写，并检查配置来源：{dataRootSource}",
                exception);
        }

        return new AppPaths(Path.GetFullPath(root), dataRootSource);
    }

    private static string? ReadRegistryRoot(out string source)
    {
        const string keyPath = @"Software\YiDaZi";
        const string valueName = "DataRoot";
        source = $@"HKEY_CURRENT_USER\{keyPath}\{valueName}";

        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(keyPath, writable: false);
            var configuredRoot = key?.GetValue(valueName) as string;
            if (string.IsNullOrWhiteSpace(configuredRoot))
            {
                return null;
            }

            if (!Path.IsPathFullyQualified(configuredRoot))
            {
                throw new InvalidDataException(
                    $"数据目录必须是绝对路径：{configuredRoot}");
            }

            return Path.GetFullPath(configuredRoot.Trim());
        }
        catch (InvalidDataException)
        {
            throw;
        }
        catch (Exception exception) when (
            exception is IOException or UnauthorizedAccessException or SecurityException)
        {
            throw new IOException($"无法读取数据目录注册表配置：{source}", exception);
        }
    }

    private static string? ReadConfiguredRoot(string bootstrapFile)
    {
        if (!File.Exists(bootstrapFile))
        {
            return null;
        }

        try
        {
            var json = File.ReadAllText(bootstrapFile, Encoding.UTF8);
            var bootstrap = JsonSerializer.Deserialize<BootstrapConfig>(
                json,
                BootstrapJsonOptions);
            if (string.IsNullOrWhiteSpace(bootstrap?.DataRoot))
            {
                throw new InvalidDataException(
                    $"数据目录引导文件缺少 dataRoot：{bootstrapFile}");
            }

            if (!Path.IsPathFullyQualified(bootstrap.DataRoot))
            {
                throw new InvalidDataException(
                    $"数据目录必须是绝对路径：{bootstrap.DataRoot}");
            }

            return Path.GetFullPath(bootstrap.DataRoot.Trim());
        }
        catch (JsonException exception)
        {
            throw new InvalidDataException(
                $"数据目录引导文件格式无效：{bootstrapFile}",
                exception);
        }
        catch (InvalidDataException)
        {
            throw;
        }
        catch (Exception exception) when (
            exception is IOException or UnauthorizedAccessException)
        {
            throw new IOException(
                $"无法读取数据目录引导文件：{bootstrapFile}",
                exception);
        }
    }

    private sealed class BootstrapConfig
    {
        public string DataRoot { get; set; } = string.Empty;
    }
}

