using System.Text.RegularExpressions;
using YiDaZi.Models;

namespace YiDaZi.Services;

public static class ChatTitleGenerator
{
    public const string NewConversationTitle = "新对话";
    public const string SelectionConversationTitle = "基于选区提问";

    private const int MaximumLength = 24;

    private static readonly Regex TaskPrefixPattern = new(
        """
        ^(?:(?:请|请你|帮我|请帮我|麻烦)(?:你)?\s*)?
        (?<task>解释|说明|分析|总结|回答|翻译|润色|改写|扩写)
        (?<suffix>一下|这段|这个|上述|以下|原文|内容|文字)?
        [：:，,\s-]*
        """,
        RegexOptions.IgnoreCase |
        RegexOptions.IgnorePatternWhitespace |
        RegexOptions.Compiled);
    private static readonly Regex GenericFragmentPattern = new(
        """
        ^(?:(?:一下|这段|这个|上述|以下|原文|内容|文字|部分|这段内容|这个内容|上述内容|以下内容)\s*)+$
        """,
        RegexOptions.IgnoreCase |
        RegexOptions.IgnorePatternWhitespace |
        RegexOptions.Compiled);

    public static bool IsAutomaticTitle(string? title)
    {
        return string.IsNullOrWhiteSpace(title) ||
               string.Equals(title, NewConversationTitle, StringComparison.Ordinal) ||
               string.Equals(title, SelectionConversationTitle, StringComparison.Ordinal);
    }

    public static string Build(string? userText, string? contextText = null)
    {
        var message = Normalize(userText);
        var prefixMatch = TaskPrefixPattern.Match(message);
        var taskName = prefixMatch.Success
            ? prefixMatch.Groups["task"].Value
            : string.Empty;
        var candidate = prefixMatch.Success
            ? message[prefixMatch.Length..]
            : message;
        candidate = TrimTitle(candidate);

        if (string.IsNullOrWhiteSpace(candidate) ||
            (!string.IsNullOrWhiteSpace(taskName) &&
             GenericFragmentPattern.IsMatch(candidate)))
        {
            var context = ExtractContext(contextText);
            if (!string.IsNullOrWhiteSpace(context))
            {
                candidate = string.IsNullOrWhiteSpace(taskName)
                    ? context
                    : $"{taskName}：{context}";
            }
        }

        if (string.IsNullOrWhiteSpace(candidate))
        {
            return NewConversationTitle;
        }

        return candidate.Length <= MaximumLength
            ? candidate
            : candidate[..MaximumLength] + "…";
    }

    public static void ApplyIfAutomatic(ChatConversation conversation)
    {
        if (!IsAutomaticTitle(conversation.Title))
        {
            return;
        }

        var firstUserMessage = conversation.Messages.FirstOrDefault(message =>
            string.Equals(
                message.Role,
                "user",
                StringComparison.OrdinalIgnoreCase) &&
            !string.IsNullOrWhiteSpace(message.Content));
        if (firstUserMessage is null)
        {
            return;
        }

        conversation.Title = Build(
            firstUserMessage.Content,
            conversation.ContextText);
    }

    private static string ExtractContext(string? contextText)
    {
        if (string.IsNullOrWhiteSpace(contextText))
        {
            return string.Empty;
        }

        foreach (var rawLine in contextText.Split(
                     ['\r', '\n'],
                     StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var line = rawLine.TrimStart('#', '-', '*', ' ');
            if (string.IsNullOrWhiteSpace(line) ||
                string.Equals(line, "CURRENT_RESULT:", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            return TrimTitle(line);
        }

        return string.Empty;
    }

    private static string Normalize(string? value)
    {
        return Regex.Replace(value?.Trim() ?? string.Empty, @"\s+", " ");
    }

    private static string TrimTitle(string value)
    {
        return value
            .Trim()
            .TrimEnd('。', '！', '？', '!', '?', '.', ',', '，', ';', '；', '：', ':');
    }
}
