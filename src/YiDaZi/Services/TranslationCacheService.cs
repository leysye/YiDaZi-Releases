using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using YiDaZi.Models;

namespace YiDaZi.Services;

public sealed class TranslationCacheService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true
    };

    private readonly string _cacheFile;
    private readonly SecretProtector _protector;
    private readonly Func<AppSettings> _settingsAccessor;
    private readonly object _syncRoot = new();

    public TranslationCacheService(
        AppPaths paths,
        SecretProtector protector,
        Func<AppSettings> settingsAccessor)
    {
        _cacheFile = Path.Combine(paths.RootDirectory, "translation-cache.json");
        _protector = protector;
        _settingsAccessor = settingsAccessor;
    }

    public string CreateKey(
        TranslationRequest request,
        AppSettings settings,
        string resolvedTargetLanguage)
    {
        var route = UnifiedModelRouteResolver.Resolve(
            settings,
            request.Mode,
            request.PromptPresetId);
        var resolvedPreset = PromptPresetCatalog.Resolve(settings, request);
        var promptTemplateIdentity = string.Join(
            '\u001F',
            resolvedPreset?.Id,
            resolvedPreset?.Version,
            resolvedPreset?.Task,
            resolvedPreset?.Template,
            request.CustomPromptTemplate);
        var providerIdentity = settings.FastTranslationProvider == FastTranslationProviders.Auto
            ? $"auto|tencent={settings.Tencent.HasCredentials}|microsoft={settings.Microsoft.HasApiKey}|ai={settings.Ai.IsConfigured}"
            : settings.FastTranslationProvider;
        var material = string.Join(
            '\u001F',
            providerIdentity,
            settings.TextTaskModelMode,
            settings.DefaultTone,
            settings.ActiveAiProfileId,
            AiPromptPolicy.Version,
            GeneralTaskPromptBuilder.PolicyVersion,
            settings.Prompts.GeneralAdditionalPrompt,
            AdditionalPromptResolver.ResolveGeneral(
                settings,
                route?.Model.Id),
            settings.Prompts.HyMt2AdditionalPrompt,
            settings.Ai.ProviderPreset,
            settings.Ai.ApiFormat,
            settings.Ai.BaseUrl,
            settings.Ai.Model,
            settings.Offline.RoutingMode,
            settings.Offline.LocalAi.BaseUrl,
            settings.Offline.LocalAi.Model,
            settings.Offline.HyMt2.ActiveProfile,
            settings.Offline.HyMt2.FastModel,
            settings.Offline.HyMt2.QualityModel,
            settings.Offline.HyMt2.ContextTokens,
            HyMt2PromptBuilder.PolicyVersion,
            settings.ApiConfiguration.ExpertMode,
            route?.Service.Id,
            route?.Service.Kind,
            route?.Service.TemplateId,
            route?.Service.BaseUrl,
            route?.Model.Id,
            route?.Model.ModelId,
            route?.Route?.PrimaryModelId,
            route?.Route?.PromptPresetId,
            route?.Route?.OutputLanguage,
            route?.Route?.Tone,
            route?.Route?.WebAccessEnabled,
            WebAccessModes.Normalize(route?.Route?.WebAccessMode),
            route?.Route?.ReasoningEffort,
            promptTemplateIdentity,
            request.SourceLanguage,
            resolvedTargetLanguage,
            request.Mode,
            request.Tone,
            request.PromptPresetId,
            request.CustomPromptTemplate,
            request.UserQuestion,
            request.WebAccessEnabled,
            WebAccessModes.Normalize(request.WebAccessMode),
            request.ReasoningEffort,
            request.Text);
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(material)))
            .ToLowerInvariant();
    }

    public bool TryGet(string key, out string? translation)
    {
        var settings = _settingsAccessor().Cache;
        if (!settings.Enabled || !settings.UseForRepeatedTranslations)
        {
            translation = null;
            return false;
        }

        lock (_syncRoot)
        {
            translation = null;
            var entries = ReadEntries();
            var entry = entries.FirstOrDefault(item =>
                string.Equals(item.Key, key, StringComparison.Ordinal));
            if (entry is null)
            {
                return false;
            }

            if (settings.RetentionDays > 0 &&
                entry.CreatedAt < DateTimeOffset.Now.AddDays(-settings.RetentionDays))
            {
                entries.Remove(entry);
                WriteEntries(entries);
                return false;
            }

            translation = _protector.Unprotect(entry.ProtectedTranslation);
            return !string.IsNullOrWhiteSpace(translation);
        }
    }

    public void Set(string key, string translation)
    {
        var settings = _settingsAccessor().Cache;
        if (!settings.Enabled)
        {
            return;
        }

        lock (_syncRoot)
        {
            var entries = ReadEntries();
            var cutoff = settings.RetentionDays > 0
                ? DateTimeOffset.Now.AddDays(-settings.RetentionDays)
                : DateTimeOffset.MinValue;
            entries.RemoveAll(item =>
                string.Equals(item.Key, key, StringComparison.Ordinal) ||
                item.CreatedAt < cutoff);
            entries.Insert(0, new CacheEntry
            {
                Key = key,
                ProtectedTranslation = _protector.Protect(translation),
                CreatedAt = DateTimeOffset.Now
            });
            if (settings.MaximumEntries > 0 &&
                entries.Count > settings.MaximumEntries)
            {
                entries.RemoveRange(
                    settings.MaximumEntries,
                    entries.Count - settings.MaximumEntries);
            }

            WriteEntries(entries);
        }
    }

    public void Clear()
    {
        lock (_syncRoot)
        {
            if (File.Exists(_cacheFile))
            {
                File.Delete(_cacheFile);
            }
        }
    }

    public IReadOnlyList<TranslationCacheEntryInfo> GetEntries()
    {
        lock (_syncRoot)
        {
            return ReadEntries()
                .OrderByDescending(entry => entry.CreatedAt)
                .Select(entry =>
                {
                    var translation = _protector.Unprotect(entry.ProtectedTranslation);
                    var preview = translation.Length <= 80
                        ? translation
                        : translation[..80] + "…";
                    return new TranslationCacheEntryInfo(
                        entry.Key,
                        preview,
                        entry.CreatedAt);
                })
                .ToList();
        }
    }

    public bool Delete(string key)
    {
        lock (_syncRoot)
        {
            var entries = ReadEntries();
            var removed = entries.RemoveAll(entry =>
                string.Equals(entry.Key, key, StringComparison.Ordinal));
            if (removed == 0)
            {
                return false;
            }

            WriteEntries(entries);
            return true;
        }
    }

    public int ApplyPolicy()
    {
        var settings = _settingsAccessor().Cache;
        if (!settings.Enabled)
        {
            return 0;
        }

        lock (_syncRoot)
        {
            var entries = ReadEntries();
            var originalCount = entries.Count;
            var cutoff = settings.RetentionDays > 0
                ? DateTimeOffset.Now.AddDays(-settings.RetentionDays)
                : DateTimeOffset.MinValue;
            entries.RemoveAll(entry => entry.CreatedAt < cutoff);
            if (settings.MaximumEntries > 0 &&
                entries.Count > settings.MaximumEntries)
            {
                entries.RemoveRange(
                    settings.MaximumEntries,
                    entries.Count - settings.MaximumEntries);
            }

            var removed = originalCount - entries.Count;
            if (removed > 0)
            {
                WriteEntries(entries);
            }

            return removed;
        }
    }

    public TranslationCacheStatistics GetStatistics()
    {
        lock (_syncRoot)
        {
            var entries = ReadEntries();
            return new TranslationCacheStatistics(
                entries.Count,
                File.Exists(_cacheFile) ? new FileInfo(_cacheFile).Length : 0);
        }
    }

    private List<CacheEntry> ReadEntries()
    {
        if (!File.Exists(_cacheFile))
        {
            return [];
        }

        try
        {
            var json = File.ReadAllText(_cacheFile, Encoding.UTF8);
            return JsonSerializer.Deserialize<List<CacheEntry>>(json, JsonOptions) ?? [];
        }
        catch (JsonException)
        {
            LocalFileRecovery.Quarantine(_cacheFile);
            return [];
        }
        catch (Exception exception) when (
            exception is IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }

    private void WriteEntries(List<CacheEntry> entries)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_cacheFile) ?? ".");
        var temporaryFile = _cacheFile + ".tmp";
        try
        {
            File.WriteAllText(
                temporaryFile,
                JsonSerializer.Serialize(entries, JsonOptions),
                new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
            File.Move(temporaryFile, _cacheFile, overwrite: true);
        }
        finally
        {
            if (File.Exists(temporaryFile))
            {
                File.Delete(temporaryFile);
            }
        }
    }

    private sealed class CacheEntry
    {
        public string Key { get; set; } = string.Empty;
        public string ProtectedTranslation { get; set; } = string.Empty;
        public DateTimeOffset CreatedAt { get; set; }
    }
}

public sealed record TranslationCacheStatistics(int EntryCount, long FileBytes);

public sealed record TranslationCacheEntryInfo(
    string Key,
    string Preview,
    DateTimeOffset CreatedAt);
