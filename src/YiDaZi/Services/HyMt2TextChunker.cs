namespace YiDaZi.Services;

public static class HyMt2TextChunker
{
    private const int SourceBudgetPercent = 40;

    public static IReadOnlyList<string> Split(string text, int contextTokens)
    {
        if (string.IsNullOrEmpty(text))
        {
            return [];
        }

        var safeContext = Math.Clamp(contextTokens, 1_024, 8_192);
        var sourceBudget = safeContext * SourceBudgetPercent;
        if (EstimateTokensX100(text) <= sourceBudget)
        {
            return [text];
        }

        var chunks = new List<string>();
        var start = 0;
        while (start < text.Length)
        {
            var cursor = start;
            var tokensX100 = 0;
            while (cursor < text.Length)
            {
                var nextTokens = tokensX100 + EstimateCharTokensX100(text[cursor]);
                if (tokensX100 > 0 && nextTokens > sourceBudget)
                {
                    break;
                }

                tokensX100 = nextTokens;
                cursor++;
            }

            if (cursor >= text.Length)
            {
                chunks.Add(text[start..]);
                break;
            }

            var splitAt = FindPreferredSplit(text, start, cursor);
            if (splitAt <= start)
            {
                splitAt = cursor;
            }

            chunks.Add(text[start..splitAt]);
            start = splitAt;
        }

        return chunks;
    }

    public static int EstimateTokensX100(string text)
    {
        var total = 0;
        foreach (var character in text)
        {
            total += EstimateCharTokensX100(character);
        }

        return total;
    }

    private static int FindPreferredSplit(string text, int start, int cursor)
    {
        var lowerBound = Math.Max(start + 1, cursor - 400);
        var lineBreak = text.LastIndexOf('\n', cursor - 1, cursor - lowerBound);
        if (lineBreak >= lowerBound)
        {
            return lineBreak + 1;
        }

        for (var index = cursor - 1; index >= lowerBound; index--)
        {
            if (text[index] is '.' or '!' or '?' or '。' or '！' or '？' or ';' or '；')
            {
                return index + 1;
            }
        }

        for (var index = cursor - 1; index >= lowerBound; index--)
        {
            if (char.IsWhiteSpace(text[index]))
            {
                return index + 1;
            }
        }

        return cursor;
    }

    private static int EstimateCharTokensX100(char character)
    {
        if (char.IsWhiteSpace(character))
        {
            return 10;
        }

        if (IsCjk(character))
        {
            return 100;
        }

        return 25;
    }

    private static bool IsCjk(char character)
    {
        return character is >= '\u3400' and <= '\u4DBF' or
            >= '\u4E00' and <= '\u9FFF' or
            >= '\u3040' and <= '\u30FF' or
            >= '\uAC00' and <= '\uD7AF';
    }
}
