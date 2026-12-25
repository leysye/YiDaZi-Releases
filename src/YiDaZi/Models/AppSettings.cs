namespace YiDaZi.Models;

public static class FastTranslationProviders
{
    public const string Auto = "auto";
    public const string Microsoft = "microsoft";
    public const string Tencent = "tencent";
    public const string Ai = "ai";
    public const string LocalHyMt2 = "local-hy-mt2";
    public const string LocalGeneral = "local-general";
}

public static class TextTaskModelModes
{
    public const string Auto = "auto";
    public const string Local = "local";
    public const string Cloud = "cloud";
    public const string Disabled = "disabled";
}

public static class AiApiFormats
{
    public const string Responses = "responses";
    public const string ChatCompletions = "chat-completions";
}

public static class AiProviderPresets
{
    public const string Custom = "custom";
    public const string Glm = "glm";
    public const string DeepSeek = "deepseek";
    public const string Kimi = "kimi";
    public const string Qwen = "qwen";
}

public sealed class AppSettings
{
    public int SchemaVersion { get; set; } = 11;

    public bool LegacyClipboardMarkerCleanupCompleted { get; set; }

    public string DefaultTargetLanguage { get; set; } = "auto";

    public string DefaultTone { get; set; } = "neutral";

    public string FastTranslationProvider { get; set; } = FastTranslationProviders.Auto;

    public string TextTaskModelMode { get; set; } = TextTaskModelModes.Auto;

    public int WorkspaceDailyTokenLimit { get; set; }

    public bool WorkspaceIncludeLocalModelsInTokenLimit { get; set; }

    public HotkeySettings Hotkeys { get; set; } = new();

    public MicrosoftTranslatorSettings Microsoft { get; set; } = new();

    public TencentTranslatorSettings Tencent { get; set; } = new();

    public AiTranslatorSettings Ai { get; set; } = new();

    public string ActiveAiProfileId { get; set; } = string.Empty;

    public List<AiTranslatorSettings> AiProfiles { get; set; } = [];

    public bool AiProfilesInitialized { get; set; }

    public SelectionToolbarSettings SelectionToolbar { get; set; } = new();

    public OfflineSettings Offline { get; set; } = new();

    public ApplicationStartupSettings ApplicationStartup { get; set; } = new();

    public TranslationCacheSettings Cache { get; set; } = new();

    public HistorySettings History { get; set; } = new();

    public ChatHistorySettings ChatHistory { get; set; } = new();

    public PromptSettings Prompts { get; set; } = new();

    public ScreenshotSettings Screenshots { get; set; } = new();

    public UnifiedApiSettings ApiConfiguration { get; set; } = new();

    public UpdateSettings Updates { get; set; } = new();
}

public sealed class TranslationCacheSettings
{
    public bool Enabled { get; set; } = true;

    public bool UseForRepeatedTranslations { get; set; }

    public int MaximumEntries { get; set; }

    public int RetentionDays { get; set; }
}

public sealed class OfflineSettings
{
    public string DictionaryPackId { get; set; } = string.Empty;

    public string RoutingMode { get; set; } = OfflineRoutingModes.OnlineFirst;

    public bool StartLocalModelWithApp { get; set; } = true;

    public LocalAiSettings LocalAi { get; set; } = new();

    public HyMt2Settings HyMt2 { get; set; } = new();

    public string PreloadModelId { get; set; } = string.Empty;
}

public sealed class ApplicationStartupSettings
{
    public bool Enabled { get; set; } = true;
}

public static class OfflineRoutingModes
{
    public const string Auto = "auto";
    public const string OnlineFirst = "online-first";
    public const string OfflineOnly = "offline-only";
}

public sealed class LocalAiSettings
{
    public string BaseUrl { get; set; } = "http://127.0.0.1:11434";

    public string Model { get; set; } = string.Empty;

    public bool DisableThinking { get; set; } = true;

    public bool IsConfigured =>
        !string.IsNullOrWhiteSpace(BaseUrl) &&
        !string.IsNullOrWhiteSpace(Model);
}

public static class HyMt2ModelProfiles
{
    public const string Fast = "fast";
    public const string Quality = "quality";
}

public sealed class HyMt2Settings
{
    public string FastModel { get; set; } = "hy-mt2:1.8b-q8";

    public string QualityModel { get; set; } = "hy-mt2:7b-q4";

    public string ActiveProfile { get; set; } = HyMt2ModelProfiles.Fast;

    public int ContextTokens { get; set; } = 4096;

    public int KeepAliveMinutes { get; set; } = 10;

    public bool PreloadWithApp { get; set; }

    public string ResolveModel()
    {
        var model = string.Equals(
            ActiveProfile,
            HyMt2ModelProfiles.Quality,
            StringComparison.OrdinalIgnoreCase)
            ? QualityModel
            : FastModel;
        return model.Trim();
    }

    public bool IsConfigured(string baseUrl)
    {
        return !string.IsNullOrWhiteSpace(baseUrl) &&
               !string.IsNullOrWhiteSpace(ResolveModel());
    }
}

public sealed class SelectionToolbarSettings
{
    public bool Enabled { get; set; } = true;

    public bool AutoTranslate { get; set; }

    public int AutoTranslateDailyCharacterLimit { get; set; } = 20_000;

    public int AutoTranslateDailyTokenLimit { get; set; } = 20_000;

    public bool AutoTranslateIncludeLocalModelsInTokenLimit { get; set; }

    public List<string> Actions { get; set; } =
    [
        SelectionActionCodes.Translate,
        SelectionActionCodes.Explain,
        SelectionActionCodes.Summarize,
        SelectionActionCodes.Chat,
        SelectionActionCodes.Speak,
        SelectionActionCodes.Copy,
        SelectionActionCodes.ExcludeApplication
    ];

    public List<string> ExcludedProcesses { get; set; } = [];
}

public static class SelectionActionCodes
{
    public const string Translate = "translate";
    public const string Explain = "explain";
    public const string Meaning = "meaning";
    public const string Summarize = "summarize";
    public const string Chat = "chat";
    public const string Polish = "polish";
    public const string Rewrite = "rewrite";
    public const string Expand = "expand";
    public const string Speak = "speak";
    public const string Copy = "copy";
    public const string ExcludeApplication = "exclude-application";
}

public sealed class PromptSettings
{
    public bool Initialized { get; set; }

    public string GeneralAdditionalPrompt { get; set; } = string.Empty;

    public string HyMt2AdditionalPrompt { get; set; } = string.Empty;

    public Dictionary<string, string> ModelAdditionalPrompts { get; set; } =
        new(StringComparer.Ordinal);
}

public sealed class ScreenshotSettings
{
    public bool MiddleButtonCaptureEnabled { get; set; } = true;

    public string MiddleButtonTriggerMode { get; set; } = MiddleCaptureModes.LongPressToCapture;

    public int MiddleDragThresholdPixels { get; set; } = 8;

    public int MinimumSelectionPixels { get; set; } = 12;
}

public static class MiddleCaptureModes
{
    public const string Drag = "drag";

    public const string LongPressToCapture = "long-press-to-capture";

    public static string Normalize(string? mode)
    {
        return string.Equals(mode, Drag, StringComparison.OrdinalIgnoreCase)
            ? Drag
            : LongPressToCapture;
    }
}

public sealed class TencentTranslatorSettings
{
    public string ProtectedSecretId { get; set; } = string.Empty;

    public string ProtectedSecretKey { get; set; } = string.Empty;

    public string Region { get; set; } = "ap-guangzhou";

    public long ProjectId { get; set; }

    public bool HasCredentials =>
        !string.IsNullOrWhiteSpace(ProtectedSecretId) &&
        !string.IsNullOrWhiteSpace(ProtectedSecretKey) &&
        !string.IsNullOrWhiteSpace(Region);
}

public sealed class HotkeySettings
{
    public string SelectionTranslation { get; set; } = "Ctrl+Alt+T";

    public string ScreenshotTranslation { get; set; } = "Ctrl+Alt+S";

    public string QuickInput { get; set; } = "Ctrl+Alt+Space";
}

public sealed class MicrosoftTranslatorSettings
{
    public string ProtectedApiKey { get; set; } = string.Empty;

    public string Region { get; set; } = string.Empty;

    public bool HasApiKey => !string.IsNullOrWhiteSpace(ProtectedApiKey);
}

public sealed class AiTranslatorSettings
{
    public string Id { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;

    public string ProviderPreset { get; set; } = AiProviderPresets.Custom;

    public string ApiFormat { get; set; } = AiApiFormats.Responses;

    public string BaseUrl { get; set; } = "https://api.openai.com/v1";

    public string Model { get; set; } = string.Empty;

    public string ProtectedApiKey { get; set; } = string.Empty;

    public bool DisableThinking { get; set; } = true;

    public bool SupportsThinking { get; set; } = true;

    public string AdditionalPrompt { get; set; } = string.Empty;

    public bool HasApiKey => !string.IsNullOrWhiteSpace(ProtectedApiKey);

    public bool IsConfigured =>
        HasApiKey &&
        !string.IsNullOrWhiteSpace(BaseUrl) &&
        !string.IsNullOrWhiteSpace(Model);
}

public sealed class HistorySettings
{
    public bool Enabled { get; set; } = true;

    public string StorageDirectory { get; set; } = string.Empty;

    public int MaximumItems { get; set; } = 100;

    public int RetentionDays { get; set; } = 30;
}

public sealed class ChatHistorySettings
{
    public bool Enabled { get; set; } = true;

    public int MaximumConversations { get; set; } = 100;

    public int RetentionDays { get; set; } = 90;
}

public sealed class UpdateSettings
{
    public string ManifestUrl { get; set; } = string.Empty;

    public bool CheckOnStartup { get; set; }
}

