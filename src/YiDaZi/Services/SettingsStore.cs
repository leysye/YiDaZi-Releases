using System.IO;
using System.Text;
using System.Text.Json;
using YiDaZi.Models;

namespace YiDaZi.Services;

public sealed class SettingsStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true
    };

    private readonly AppPaths _paths;
    private readonly object _syncRoot = new();

    public SettingsStore(AppPaths paths)
    {
        _paths = paths;
    }

    public AppSettings Load()
    {
        lock (_syncRoot)
        {
            if (!File.Exists(_paths.SettingsFile))
            {
                return new AppSettings();
            }

            try
            {
                var json = File.ReadAllText(_paths.SettingsFile, Encoding.UTF8);
                return JsonSerializer.Deserialize<AppSettings>(json, JsonOptions) ?? new AppSettings();
            }
            catch (JsonException)
            {
                LocalFileRecovery.Quarantine(_paths.SettingsFile);
                return new AppSettings();
            }
            catch (IOException)
            {
                return new AppSettings();
            }
            catch (UnauthorizedAccessException)
            {
                return new AppSettings();
            }
        }
    }

    public void Save(AppSettings settings)
    {
        lock (_syncRoot)
        {
            Directory.CreateDirectory(_paths.RootDirectory);
            var json = JsonSerializer.Serialize(settings, JsonOptions);
            var temporaryFile = _paths.SettingsFile + ".tmp";

            try
            {
                File.WriteAllText(temporaryFile, json, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
                File.Move(temporaryFile, _paths.SettingsFile, overwrite: true);
            }
            finally
            {
                if (File.Exists(temporaryFile))
                {
                    File.Delete(temporaryFile);
                }
            }
        }
    }
}

