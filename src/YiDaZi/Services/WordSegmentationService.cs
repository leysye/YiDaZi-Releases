using System.Globalization;
using Windows.Data.Text;

namespace YiDaZi.Services;

public sealed record WordSpan(string Word, int Start, int Length);

public static class WordSegmentationService
{
    public static IReadOnlyList<WordSpan> GetWordSpans(string text, string languageCode)
    {
        if (string.IsNullOrEmpty(text))
        {
            return [];
        }

        try
        {
            var spans = new List<WordSpan>();
            var segmenter = new WordsSegmenter(NormalizeLanguage(languageCode));
            foreach (var token in segmenter.GetTokens(text))
            {
                var start = checked((int)token.SourceTextSegment.StartPosition);
                var length = checked((int)token.SourceTextSegment.Length);
                var candidate = text.Substring(start, length);
                if (!IsUsefulWord(candidate))
                {
                    continue;
                }

                var leading = candidate.Length - candidate.TrimStart().Length;
                var trailing = candidate.Length - candidate.TrimEnd().Length;
                start += leading;
                length -= leading + trailing;
                if (length > 0)
                {
                    spans.Add(new WordSpan(
                        text.Substring(start, length),
                        start,
                        length));
                }
            }

            if (spans.Count > 0)
            {
                return spans
                    .OrderBy(span => span.Start)
                    .ToList();
            }
        }
        catch
        {
            // Fall through to Unicode tokenization.
        }

        return ExtractFallbackSpans(text);
    }

    public static string? GetWordAt(string text, int characterIndex, string languageCode)
    {
        return GetWordSpanAt(text, characterIndex, languageCode)?.Word;
    }

    public static WordSpan? GetWordSpanAt(
        string text,
        int characterIndex,
        string languageCode)
    {
        if (string.IsNullOrEmpty(text) ||
            characterIndex < 0 ||
            characterIndex >= text.Length)
        {
            return null;
        }

        try
        {
            var language = NormalizeLanguage(languageCode);
            var segmenter = new WordsSegmenter(language);
            foreach (var token in segmenter.GetTokens(text))
            {
                var start = checked((int)token.SourceTextSegment.StartPosition);
                var length = checked((int)token.SourceTextSegment.Length);
                if (characterIndex < start || characterIndex >= start + length)
                {
                    continue;
                }

                var candidate = text.Substring(start, length);
                if (!IsUsefulWord(candidate))
                {
                    return null;
                }

                var leading = candidate.Length - candidate.TrimStart().Length;
                var trailing = candidate.Length - candidate.TrimEnd().Length;
                start += leading;
                length -= leading + trailing;
                return new WordSpan(text.Substring(start, length), start, length);
            }
        }
        catch
        {
            // Fall back to a conservative Unicode token below.
        }

        return ExtractFallbackWord(text, characterIndex);
    }

    private static string NormalizeLanguage(string languageCode)
    {
        return languageCode.ToLowerInvariant() switch
        {
            "zh-hans" => "zh-Hans-CN",
            "zh-hant" => "zh-Hant-TW",
            "en" => "en-US",
            "ja" => "ja-JP",
            "ko" => "ko-KR",
            _ => languageCode
        };
    }

    private static WordSpan? ExtractFallbackWord(string text, int characterIndex)
    {
        var category = CharUnicodeInfo.GetUnicodeCategory(text[characterIndex]);
        var isCjk = IsCjk(text[characterIndex]);
        var isLetterOrDigit =
            CharUnicodeInfo.GetUnicodeCategory(text[characterIndex]) is
                UnicodeCategory.UppercaseLetter or
                UnicodeCategory.LowercaseLetter or
                UnicodeCategory.TitlecaseLetter or
                UnicodeCategory.ModifierLetter or
                UnicodeCategory.OtherLetter or
                UnicodeCategory.DecimalDigitNumber;
        if (!isCjk &&
            category is not UnicodeCategory.UppercaseLetter and
                not UnicodeCategory.LowercaseLetter and
                not UnicodeCategory.TitlecaseLetter and
                not UnicodeCategory.ModifierLetter and
                not UnicodeCategory.OtherLetter and
                not UnicodeCategory.DecimalDigitNumber)
        {
            return null;
        }

        var start = characterIndex;
        var end = characterIndex + 1;
        while (start > 0 && IsWordCharacter(text[start - 1], isCjk))
        {
            start--;
        }

        while (end < text.Length && IsWordCharacter(text[end], isCjk))
        {
            end++;
        }

        var candidate = text[start..end];
        if (!isLetterOrDigit || candidate.Length > 40)
        {
            return null;
        }

        return new WordSpan(candidate, start, end - start);
    }

    private static IReadOnlyList<WordSpan> ExtractFallbackSpans(string text)
    {
        var spans = new List<WordSpan>();
        var index = 0;
        while (index < text.Length)
        {
            if (!char.IsLetterOrDigit(text[index]) && !IsCjk(text[index]))
            {
                index++;
                continue;
            }

            var cjkMode = IsCjk(text[index]);
            var start = index;
            index++;
            while (index < text.Length && IsWordCharacter(text[index], cjkMode))
            {
                index++;
            }

            spans.Add(new WordSpan(text[start..index], start, index - start));
        }

        return spans;
    }

    private static bool IsWordCharacter(char value, bool cjkMode)
    {
        if (cjkMode)
        {
            return IsCjk(value);
        }

        return char.IsLetterOrDigit(value) || value is '\'' or '’' or '-' or '_';
    }

    private static bool IsUsefulWord(string value)
    {
        return value.Any(character =>
            char.IsLetterOrDigit(character) ||
            IsCjk(character));
    }

    private static bool IsCjk(char value)
    {
        return value is >= '\u3400' and <= '\u9FFF' or
            >= '\u3040' and <= '\u30FF' or
            >= '\uAC00' and <= '\uD7AF';
    }
}
