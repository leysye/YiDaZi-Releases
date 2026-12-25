using System.Globalization;
using YiDaZi.Models;

namespace YiDaZi.Services;

public static class ModelContextBudgetService
{
    public static int EstimateTokens(string? text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return 0;
        }

        var cjkCharacters = 0;
        var otherCharacters = 0;
        foreach (var character in text)
        {
            if (char.IsWhiteSpace(character))
            {
                continue;
            }

            if (IsCjk(character))
            {
                cjkCharacters++;
            }
            else if (CharUnicodeInfo.GetUnicodeCategory(character) is
                     UnicodeCategory.UppercaseLetter or
                     UnicodeCategory.LowercaseLetter or
                     UnicodeCategory.TitlecaseLetter or
                     UnicodeCategory.ModifierLetter or
                     UnicodeCategory.OtherLetter or
                     UnicodeCategory.DecimalDigitNumber or
                     UnicodeCategory.ConnectorPunctuation)
            {
                otherCharacters++;
            }
            else
            {
                otherCharacters++;
            }
        }

        return cjkCharacters + (int)Math.Ceiling(otherCharacters / 4d);
    }

    public static void EnsureChatFits(
        ChatConversation conversation,
        ResolvedModelRoute route,
        string instructions)
    {
        var contextTokens = route.Service.Kind == ApiServiceKinds.Ollama
            ? Math.Clamp(route.Model.ContextTokens, 1_024, 32_768)
            : Math.Max(1_024, route.Model.ContextTokens);
        var outputReserve = Math.Max(256, contextTokens / 4);
        var protocolOverhead = Math.Max(64, contextTokens / 32);
        var inputTokens = EstimateTokens(instructions);
        foreach (var message in conversation.Messages.Where(message =>
                     string.Equals(message.Role, "user", StringComparison.OrdinalIgnoreCase) ||
                     string.Equals(message.Role, "assistant", StringComparison.OrdinalIgnoreCase)))
        {
            inputTokens += EstimateTokens(message.Content) + 4;
        }

        if (inputTokens + outputReserve + protocolOverhead > contextTokens)
        {
            throw new TranslationServiceException(
                $"当前聊天内容预计 {inputTokens:N0} Token，超过模型“{route.Model.DisplayName}”" +
                $"可用于输入和输出的 {contextTokens:N0} Token 上下文窗口。" +
                "请缩短文件或历史消息，或在 API 服务设置中提高该模型的上下文 Token。");
        }
    }

    private static bool IsCjk(char value)
    {
        return value is >= '\u3400' and <= '\u9FFF' or
            >= '\u3040' and <= '\u30FF' or
            >= '\uAC00' and <= '\uD7AF';
    }
}
