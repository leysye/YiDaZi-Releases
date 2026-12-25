namespace YiDaZi.Models;

public sealed class HistoryItem
{
    public Guid Id { get; init; } = Guid.NewGuid();

    public string Original { get; init; } = string.Empty;

    public string Translation { get; init; } = string.Empty;

    public string SourceLanguage { get; init; } = string.Empty;

    public string TargetLanguage { get; init; } = string.Empty;

    public string Provider { get; init; } = string.Empty;

    public bool UsedAi { get; init; }

    public DateTimeOffset CreatedAt { get; init; } = DateTimeOffset.Now;

    public string DisplayTime => CreatedAt.LocalDateTime.ToString("MM-dd HH:mm");
}

