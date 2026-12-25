namespace YiDaZi.Models;

public enum TextProcessingMode
{
    Translate,
    Polish,
    Summarize,
    Explain,
    Meaning,
    Answer,
    Chat,
    Rewrite,
    Expand
}

public sealed record TranslationRequest(
    string Text,
    string SourceLanguage,
    string TargetLanguage,
    bool UseAi,
    TextProcessingMode Mode = TextProcessingMode.Translate,
    string Tone = "neutral",
    bool BypassCache = false,
    string? PromptPresetId = null,
    string? CustomPromptTemplate = null,
    string? UserQuestion = null,
    bool WebAccessEnabled = false,
    string ReasoningEffort = "off",
    string WebAccessMode = WebAccessModes.Off);

public sealed record TranslationResult(
    string Text,
    string Provider,
    string TargetLanguage,
    string? DetectedLanguage = null,
    bool FromCache = false,
    IReadOnlyList<WebSourceReference>? Sources = null,
    string ReasoningContent = "",
    int WebContextTokens = 0);

public sealed record WebSourceReference(
    int Id,
    string Title,
    string Url,
    string? PublishedAt = null);

public sealed record LanguageOption(string Code, string DisplayName)
{
    public override string ToString() => DisplayName;
}

public sealed record TextTaskOption(TextProcessingMode Mode, string DisplayName)
{
    public override string ToString() => DisplayName;
}

public sealed record ToneOption(string Code, string DisplayName)
{
    public override string ToString() => DisplayName;
}

public sealed class TranslationServiceException : Exception
{
    public TranslationServiceException(string message)
        : base(message)
    {
    }

    public TranslationServiceException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}

