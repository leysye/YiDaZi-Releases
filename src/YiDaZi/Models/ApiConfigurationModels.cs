namespace YiDaZi.Models;

public static class ApiServiceKinds
{
    public const string OpenAiCompatible = "openai-compatible";
    public const string Ollama = "ollama";
    public const string TencentTmt = "tencent-tmt";
    public const string MicrosoftTranslator = "microsoft-translator";
}

public static class ModelCapabilities
{
    public const string Translate = "translate";
    public const string Explain = "explain";
    public const string Meaning = "meaning";
    public const string Summarize = "summarize";
    public const string Answer = "answer";
    public const string Chat = "chat";
    public const string Polish = "polish";
    public const string Rewrite = "rewrite";
    public const string Expand = "expand";
    public const string Vision = "vision";

    public static IReadOnlyList<string> General { get; } =
    [
        Translate,
        Explain,
        Meaning,
        Summarize,
        Answer,
        Chat,
        Polish,
        Rewrite,
        Expand
    ];

    public static IReadOnlyList<string> TranslationOnly { get; } = [Translate];

    public static string FromMode(TextProcessingMode mode)
    {
        return mode switch
        {
            TextProcessingMode.Translate => Translate,
            TextProcessingMode.Explain => Explain,
            TextProcessingMode.Meaning => Meaning,
            TextProcessingMode.Summarize => Summarize,
            TextProcessingMode.Answer => Answer,
            TextProcessingMode.Chat => Chat,
            TextProcessingMode.Polish => Polish,
            TextProcessingMode.Rewrite => Rewrite,
            TextProcessingMode.Expand => Expand,
            _ => string.Empty
        };
    }
}

public static class ReasoningEfforts
{
    public const string Off = "off";
    public const string Low = "low";
    public const string Medium = "medium";
    public const string High = "high";

    public static string Normalize(string? value)
    {
        return value?.Trim().ToLowerInvariant() switch
        {
            Low => Low,
            Medium => Medium,
            High => High,
            _ => Off
        };
    }

    public static bool IsAvailable(ModelProfile? model)
    {
        return model is { SupportsThinking: true, DisableThinking: false };
    }

    public static string ResolveForModel(
        ModelProfile? model,
        string? requested)
    {
        return IsAvailable(model)
            ? Normalize(requested)
            : Off;
    }
}

public static class WebAccessModes
{
    public const string Off = "off";
    public const string Auto = "auto";
    public const string Always = "always";

    public static string Normalize(string? value)
    {
        return value?.Trim().ToLowerInvariant() switch
        {
            Auto => Auto,
            Always => Always,
            _ => Off
        };
    }

    public static string FromLegacy(bool enabled)
    {
        return enabled ? Always : Off;
    }

    public static bool IsEnabled(string? value)
    {
        return Normalize(value) != Off;
    }
}

public sealed class UnifiedApiSettings
{
    public bool Initialized { get; set; }

    public bool ExpertMode { get; set; }

    public string PrimaryModelId { get; set; } = string.Empty;

    public string TranslationModelId { get; set; } = string.Empty;

    public string FallbackModelId { get; set; } = string.Empty;

    public List<ApiServiceProfile> Services { get; set; } = [];

    public List<ModelProfile> Models { get; set; } = [];

    public List<TaskModelRoute> TaskRoutes { get; set; } = [];

    public List<PromptPreset> PromptPresets { get; set; } = [];
}

public sealed class ApiServiceProfile
{
    public string Id { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;

    public string TemplateId { get; set; } = AiProviderPresets.Custom;

    public string Kind { get; set; } = ApiServiceKinds.OpenAiCompatible;

    public string Protocol { get; set; } = AiApiFormats.ChatCompletions;

    public string BaseUrl { get; set; } = string.Empty;

    public string ProtectedApiKey { get; set; } = string.Empty;

    public string ProtectedSecretId { get; set; } = string.Empty;

    public string ProtectedSecretKey { get; set; } = string.Empty;

    public string Region { get; set; } = string.Empty;

    public long ProjectId { get; set; }

    public bool IsEnabled { get; set; } = true;

    public DateTimeOffset? LastTestedAt { get; set; }

    public string LastTestMessage { get; set; } = string.Empty;

    public bool IsConfigured
    {
        get
        {
            return Kind switch
            {
                ApiServiceKinds.Ollama =>
                    !string.IsNullOrWhiteSpace(BaseUrl),
                ApiServiceKinds.TencentTmt =>
                    !string.IsNullOrWhiteSpace(ProtectedSecretId) &&
                    !string.IsNullOrWhiteSpace(ProtectedSecretKey) &&
                    !string.IsNullOrWhiteSpace(Region),
                ApiServiceKinds.MicrosoftTranslator =>
                    !string.IsNullOrWhiteSpace(ProtectedApiKey),
                _ =>
                    !string.IsNullOrWhiteSpace(BaseUrl) &&
                    !string.IsNullOrWhiteSpace(ProtectedApiKey)
            };
        }
    }
}

public sealed class ModelProfile
{
    public string Id { get; set; } = string.Empty;

    public string ServiceId { get; set; } = string.Empty;

    public string ModelId { get; set; } = string.Empty;

    public string DisplayName { get; set; } = string.Empty;

    public List<string> Capabilities { get; set; } = [];

    public bool IsEnabled { get; set; } = true;

    public bool SupportsThinking { get; set; } = true;

    public bool DisableThinking { get; set; } = true;

    public int ContextTokens { get; set; } = 4_096;

    public int KeepAliveMinutes { get; set; } = 10;

    public bool Supports(string capability)
    {
        return Capabilities.Contains(capability, StringComparer.OrdinalIgnoreCase);
    }
}

public sealed class TaskModelRoute
{
    public string Task { get; set; } = string.Empty;

    public string PrimaryModelId { get; set; } = string.Empty;

    public string FallbackModelId { get; set; } = string.Empty;

    public string PromptPresetId { get; set; } = string.Empty;

    public string OutputLanguage { get; set; } = "auto";

    public string Tone { get; set; } = "neutral";

    public bool WebAccessEnabled { get; set; }

    public string WebAccessMode { get; set; } = WebAccessModes.Off;

    public string ReasoningEffort { get; set; } = ReasoningEfforts.Off;
}

public sealed class PromptPreset
{
    public string Id { get; set; } = string.Empty;

    public string Task { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;

    public string Description { get; set; } = string.Empty;

    public string Template { get; set; } = string.Empty;

    public bool IsBuiltIn { get; set; }

    public bool IsDefault { get; set; }

    public string Version { get; set; } = "1";
}

public sealed class ChatConversationMessage
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");

    public string Role { get; set; } = "user";

    public string Content { get; set; } = string.Empty;

    public string ReasoningContent { get; set; } = string.Empty;

    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.Now;
}

public sealed class ChatConversation
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");

    public string Title { get; set; } = "新对话";

    public string ModelProfileId { get; set; } = string.Empty;

    public string PromptPresetId { get; set; } = string.Empty;

    public string ContextText { get; set; } = string.Empty;

    public bool WebAccessEnabled { get; set; }

    public string WebAccessMode { get; set; } = WebAccessModes.Off;

    public string ReasoningEffort { get; set; } = ReasoningEfforts.Off;

    public int LastWebContextTokens { get; set; }

    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.Now;

    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.Now;

    public List<ChatConversationMessage> Messages { get; set; } = [];
}
