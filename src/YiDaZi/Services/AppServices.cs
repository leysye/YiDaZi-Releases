using YiDaZi.Models;

namespace YiDaZi.Services;

public sealed class AppServices
{
    public AppServices()
    {
        Paths = AppPaths.Create();
        SecretProtector = new SecretProtector();
        SettingsStore = new SettingsStore(Paths);
        Settings = SettingsStore.Load();
        AiProfileManager.EnsureActiveProfile(Settings);
        var originalSchemaVersion = Settings.SchemaVersion;
        if (SettingsMigrationService.Apply(Settings))
        {
            CreateMigrationBackupIfNeeded(originalSchemaVersion);
            SettingsStore.Save(Settings);
        }

        TranslationService = new TranslationService(SecretProtector);
        ChatHistoryStore = new ChatHistoryStore(
            Paths,
            SecretProtector,
            () => Settings);
        ChatService = new ChatService(
            TranslationService,
            ChatHistoryStore,
            () => Settings);
        HistoryStore = new HistoryStore(Paths, SecretProtector, () => Settings);
        RuntimeLog = new RuntimeLogService(Paths);
        try
        {
            HistoryStore.ApplyPolicy();
        }
        catch (Exception exception) when (
            exception is IOException or UnauthorizedAccessException)
        {
            RuntimeLog.Write("history-policy-startup", exception);
        }
        TokenUsageStore = new DailyTokenUsageStore(Paths);
        TranslationCache = new TranslationCacheService(
            Paths,
            SecretProtector,
            () => Settings);
        OfflinePackManager = new OfflinePackManager(Paths);
        LocalDictionary = new LocalDictionaryService(
            OfflinePackManager,
            () => Settings.Offline.DictionaryPackId);
        OllamaDiscovery = new OllamaDiscoveryService();
        StartupRegistration = new StartupRegistrationService();
        UpdateService = new UpdateService(Paths);
    }

    public AppPaths Paths { get; }

    public SecretProtector SecretProtector { get; }

    public SettingsStore SettingsStore { get; }

    public AppSettings Settings { get; private set; }

    public TranslationService TranslationService { get; }

    public ChatHistoryStore ChatHistoryStore { get; }

    public ChatService ChatService { get; }

    public HistoryStore HistoryStore { get; }

    public DailyTokenUsageStore TokenUsageStore { get; }

    public TranslationCacheService TranslationCache { get; }

    public OfflinePackManager OfflinePackManager { get; }

    public LocalDictionaryService LocalDictionary { get; }

    public OllamaDiscoveryService OllamaDiscovery { get; }

    public StartupRegistrationService StartupRegistration { get; }

    public UpdateService UpdateService { get; }

    public RuntimeLogService RuntimeLog { get; }

    public void SaveSettings()
    {
        AiProfileManager.CaptureActiveProfile(Settings);
        SettingsStore.Save(Settings);
    }

    private void CreateMigrationBackupIfNeeded(int originalSchemaVersion)
    {
        if (originalSchemaVersion >= Settings.SchemaVersion ||
            !File.Exists(Paths.SettingsFile))
        {
            return;
        }

        var backupFile = Path.Combine(
            Paths.RootDirectory,
            $"settings.v{originalSchemaVersion}.backup.json");
        if (!File.Exists(backupFile))
        {
            File.Copy(Paths.SettingsFile, backupFile, overwrite: false);
        }
    }

    public HistoryMigrationResult MoveHistoryDirectory(string? targetDirectory)
    {
        var previousDirectory = Settings.History.StorageDirectory;
        var sourceFile = HistoryStore.CurrentHistoryFile;
        var targetFile = HistoryStore.ResolveHistoryFile(targetDirectory);
        if (string.Equals(
                Path.GetFullPath(sourceFile),
                Path.GetFullPath(targetFile),
                StringComparison.OrdinalIgnoreCase))
        {
            return new HistoryMigrationResult(sourceFile, targetFile);
        }

        HistoryStore.MoveHistoryFile(sourceFile, targetFile);
        try
        {
            Settings.History.StorageDirectory =
                HistoryStore.NormalizeStorageDirectory(targetDirectory);
            SaveSettings();
            if (File.Exists(sourceFile))
            {
                throw new IOException("历史迁移后原文件仍然存在，操作已中止。");
            }

            return new HistoryMigrationResult(sourceFile, targetFile);
        }
        catch
        {
            Settings.History.StorageDirectory = previousDirectory;
            try
            {
                HistoryStore.MoveHistoryFile(targetFile, sourceFile);
            }
            catch
            {
                // The exception below reports the migration failure and the recoverable path.
            }

            throw;
        }
    }
}
