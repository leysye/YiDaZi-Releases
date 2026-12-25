using YiDaZi.Models;

namespace YiDaZi.Services;

public static class TextTaskCatalog
{
    public static IReadOnlyList<TextTaskOption> Tasks { get; } =
    [
        new(TextProcessingMode.Translate, "翻译"),
        new(TextProcessingMode.Explain, "解释"),
        new(TextProcessingMode.Meaning, "含义"),
        new(TextProcessingMode.Summarize, "总结"),
        new(TextProcessingMode.Answer, "问答"),
        new(TextProcessingMode.Polish, "润色"),
        new(TextProcessingMode.Rewrite, "改写"),
        new(TextProcessingMode.Expand, "扩写"),
        new(TextProcessingMode.Chat, "聊天")
    ];

    public static IReadOnlyList<TextTaskOption> UserFacingTasks { get; } =
        Tasks.Where(task => task.Mode != TextProcessingMode.Meaning).ToList();

    public static IReadOnlyList<ToneOption> Tones { get; } =
    [
        new("neutral", "中性"),
        new("formal", "正式"),
        new("academic", "学术"),
        new("concise", "简洁"),
        new("casual", "口语")
    ];

    public static string GetTaskName(TextProcessingMode mode)
    {
        return Tasks.First(task => task.Mode == mode).DisplayName;
    }

    public static string GetToneInstruction(string tone)
    {
        return tone switch
        {
            "formal" => "Use a formal and professional tone.",
            "academic" => "Use a precise academic tone and avoid colloquialisms.",
            "concise" => "Be concise while preserving all essential information.",
            "casual" => "Use a natural conversational tone.",
            _ => "Use a clear neutral tone."
        };
    }
}
