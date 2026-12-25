using System.IO;
using System.Text;
using System.Text.Json;
using YiDaZi.Models;

namespace YiDaZi.Services;

public sealed class HistoryStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true
    };

    private readonly AppPaths _paths;
    private readonly SecretProtector _protector;
    private readonly Func<AppSettings> _settingsAccessor;
    private readonly object _syncRoot = new();

    public HistoryStore(
        AppPaths paths,
        SecretProtector protector,
        Func<AppSettings> settingsAccessor)
    {
        _paths = paths;
        _protector = protector;
        _settingsAccessor = settingsAccessor;
    }

    public string CurrentHistoryFile => ResolveHistoryFile(
        _settingsAccessor().History.StorageDirectory);

    public string ResolveHistoryFile(string? storageDirectory)
    {
        if (string.IsNullOrWhiteSpace(storageDirectory))
        {
            return _paths.HistoryFile;
        }

        return Path.Combine(Path.GetFullPath(storageDirectory), "history.json");
    }

    public static string NormalizeStorageDirectory(string? storageDirectory)
    {
        return string.IsNullOrWhiteSpace(storageDirectory)
            ? string.Empty
            : Path.GetFullPath(storageDirectory.Trim());
    }

    public IReadOnlyList<HistoryItem> Load()
    {
        lock (_syncRoot)
        {
            var persisted = ReadPersisted();
            var settings = _settingsAccessor().History;
            if (ApplyPolicyToPersisted(persisted, settings))
            {
                WritePersisted(persisted);
            }
            var cutoff = settings.RetentionDays > 0
                ? DateTimeOffset.Now.AddDays(-settings.RetentionDays)
                : DateTimeOffset.MinValue;

            var items = new List<HistoryItem>(persisted.Count);
            foreach (var stored in persisted.OrderByDescending(item => item.CreatedAt))
            {
                if (stored.CreatedAt < cutoff)
                {
                    continue;
                }

                var original = _protector.Unprotect(stored.ProtectedOriginal);
                var translation = _protector.Unprotect(stored.ProtectedTranslation);
                if (string.IsNullOrWhiteSpace(original) || string.IsNullOrWhiteSpace(translation))
                {
                    continue;
                }

                items.Add(new HistoryItem
                {
                    Id = stored.Id,
                    Original = original,
                    Translation = translation,
                    SourceLanguage = stored.SourceLanguage,
                    TargetLanguage = stored.TargetLanguage,
                    Provider = stored.Provider,
                    UsedAi = stored.UsedAi,
                    CreatedAt = stored.CreatedAt
                });
            }

            return settings.MaximumItems > 0
                ? items.Take(settings.MaximumItems).ToList()
                : items;
        }
    }

    public int ApplyPolicy()
    {
        lock (_syncRoot)
        {
            var persisted = ReadPersisted();
            var originalCount = persisted.Count;
            if (!ApplyPolicyToPersisted(
                    persisted,
                    _settingsAccessor().History))
            {
                return 0;
            }

            WritePersisted(persisted);
            return originalCount - persisted.Count;
        }
    }

    public void Add(HistoryItem item)
    {
        var settings = _settingsAccessor().History;
        if (!settings.Enabled)
        {
            return;
        }

        lock (_syncRoot)
        {
            var persisted = ReadPersisted();
            var cutoff = settings.RetentionDays > 0
                ? DateTimeOffset.Now.AddDays(-settings.RetentionDays)
                : DateTimeOffset.MinValue;

            persisted.RemoveAll(existing => existing.CreatedAt < cutoff);
            persisted.Insert(0, new StoredHistoryItem
            {
                Id = item.Id,
                ProtectedOriginal = _protector.Protect(item.Original),
                ProtectedTranslation = _protector.Protect(item.Translation),
                SourceLanguage = item.SourceLanguage,
                TargetLanguage = item.TargetLanguage,
                Provider = item.Provider,
                UsedAi = item.UsedAi,
                CreatedAt = item.CreatedAt
            });

            if (settings.MaximumItems > 0 &&
                persisted.Count > settings.MaximumItems)
            {
                persisted.RemoveRange(
                    settings.MaximumItems,
                    persisted.Count - settings.MaximumItems);
            }

            WritePersisted(persisted);
        }
    }

    public void Clear()
    {
        lock (_syncRoot)
        {
            var historyFile = CurrentHistoryFile;
            if (File.Exists(historyFile))
            {
                File.Delete(historyFile);
            }
        }
    }

    public bool Delete(Guid id)
    {
        lock (_syncRoot)
        {
            var persisted = ReadPersisted();
            var removed = persisted.RemoveAll(item => item.Id == id);
            if (removed == 0)
            {
                return false;
            }

            WritePersisted(persisted);
            return true;
        }
    }

    public static void MoveHistoryFile(string sourceFile, string targetFile)
    {
        var source = Path.GetFullPath(sourceFile);
        var target = Path.GetFullPath(targetFile);
        if (string.Equals(source, target, StringComparison.OrdinalIgnoreCase) ||
            !File.Exists(source))
        {
            return;
        }

        Directory.CreateDirectory(Path.GetDirectoryName(target) ?? ".");
        var targetDirectory = Path.GetDirectoryName(target)
                              ?? throw new InvalidOperationException("目标目录无效。");
        var temporaryFile = Path.Combine(
            targetDirectory,
            $".{Path.GetFileName(target)}.{Guid.NewGuid():N}.migrating");
        var targetWritten = false;
        try
        {
            try
            {
                // Same-volume move is atomic and removes the source immediately.
                File.Move(source, target, overwrite: true);
                return;
            }
            catch (IOException)
            {
                // Cross-volume moves are implemented as copy + verify + delete.
            }

            File.Copy(source, temporaryFile, overwrite: true);
            VerifyFileCopy(source, temporaryFile);
            File.Move(temporaryFile, target, overwrite: true);
            targetWritten = true;
            File.Delete(source);
        }
        catch
        {
            if (targetWritten && File.Exists(source) && File.Exists(target))
            {
                // A failed migration must not leave a duplicate payload behind.
                try
                {
                    File.Delete(target);
                }
                catch
                {
                    // Preserve the original exception and the source file.
                }
            }

            throw;
        }
        finally
        {
            if (File.Exists(temporaryFile))
            {
                File.Delete(temporaryFile);
            }
        }
    }

    public void ExportCsv(string destinationFile)
    {
        var items = Load();
        var fullPath = Path.GetFullPath(destinationFile);
        Directory.CreateDirectory(Path.GetDirectoryName(fullPath) ?? ".");

        using var writer = new StreamWriter(
            fullPath,
            append: false,
            new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
        writer.WriteLine("时间,服务商,源语言,目标语言,原文,译文");
        foreach (var item in items.OrderBy(item => item.CreatedAt))
        {
            writer.WriteLine(string.Join(
                ",",
                EscapeCsv(item.CreatedAt.LocalDateTime.ToString("yyyy-MM-dd HH:mm:ss")),
                EscapeCsv(item.Provider),
                EscapeCsv(item.SourceLanguage),
                EscapeCsv(item.TargetLanguage),
                EscapeCsv(item.Original),
                EscapeCsv(item.Translation)));
        }
    }

    private List<StoredHistoryItem> ReadPersisted()
    {
        var historyFile = CurrentHistoryFile;
        if (!File.Exists(historyFile))
        {
            return [];
        }

        try
        {
            var json = File.ReadAllText(historyFile, Encoding.UTF8);
            return JsonSerializer.Deserialize<List<StoredHistoryItem>>(json, JsonOptions) ?? [];
        }
        catch (JsonException)
        {
            LocalFileRecovery.Quarantine(CurrentHistoryFile);
            return [];
        }
        catch (Exception exception) when (
            exception is IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }

    private static bool ApplyPolicyToPersisted(
        List<StoredHistoryItem> persisted,
        HistorySettings settings)
    {
        var cutoff = settings.RetentionDays > 0
            ? DateTimeOffset.Now.AddDays(-settings.RetentionDays)
            : DateTimeOffset.MinValue;
        var originalCount = persisted.Count;
        persisted.RemoveAll(item => item.CreatedAt < cutoff);
        persisted.Sort((left, right) =>
            right.CreatedAt.CompareTo(left.CreatedAt));
        if (settings.MaximumItems > 0 &&
            persisted.Count > settings.MaximumItems)
        {
            persisted.RemoveRange(
                settings.MaximumItems,
                persisted.Count - settings.MaximumItems);
        }
        return persisted.Count != originalCount;
    }

    private void WritePersisted(List<StoredHistoryItem> items)
    {
        var historyFile = CurrentHistoryFile;
        var historyDirectory = Path.GetDirectoryName(historyFile)
                               ?? throw new InvalidOperationException("历史目录无效。");
        Directory.CreateDirectory(historyDirectory);
        var json = JsonSerializer.Serialize(items, JsonOptions);
        var temporaryFile = historyFile + ".tmp";

        try
        {
            File.WriteAllText(
                temporaryFile,
                json,
                new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
            File.Move(temporaryFile, historyFile, overwrite: true);
        }
        finally
        {
            if (File.Exists(temporaryFile))
            {
                File.Delete(temporaryFile);
            }
        }
    }

    private static string EscapeCsv(string? value)
    {
        return $"\"{(value ?? string.Empty).Replace("\"", "\"\"")}\"";
    }

    private static void VerifyFileCopy(string source, string target)
    {
        if (new FileInfo(source).Length != new FileInfo(target).Length)
        {
            throw new IOException("历史文件迁移后的长度校验失败。");
        }

        using var sourceStream = File.OpenRead(source);
        using var targetStream = File.OpenRead(target);
        var sourceHash = System.Security.Cryptography.SHA256.HashData(sourceStream);
        var targetHash = System.Security.Cryptography.SHA256.HashData(targetStream);
        if (!sourceHash.AsSpan().SequenceEqual(targetHash))
        {
            throw new IOException("历史文件迁移后的内容校验失败。");
        }
    }

    private sealed class StoredHistoryItem
    {
        public Guid Id { get; set; }

        public string ProtectedOriginal { get; set; } = string.Empty;

        public string ProtectedTranslation { get; set; } = string.Empty;

        public string SourceLanguage { get; set; } = string.Empty;

        public string TargetLanguage { get; set; } = string.Empty;

        public string Provider { get; set; } = string.Empty;

        public bool UsedAi { get; set; }

        public DateTimeOffset CreatedAt { get; set; }
    }
}

public sealed record HistoryMigrationResult(
    string SourceFile,
    string TargetFile);

