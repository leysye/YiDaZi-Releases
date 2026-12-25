using System.Text.RegularExpressions;
using YiDaZi.Models;

namespace YiDaZi.Services;

public static partial class LanguageCatalog
{
    public const string Auto = "auto";
    private const int MinimumMixedTextHanPercentage = 15;

    public static IReadOnlyList<LanguageOption> TargetOptions { get; } =
    [
        new(Auto, "自动（按任务）"),
        new("zh-Hans", "简体中文"),
        new("en", "英语"),
        new("ja", "日语"),
        new("ko", "韩语"),
        new("fr", "法语"),
        new("de", "德语"),
        new("es", "西班牙语"),
        new("ru", "俄语"),
        new("pt", "葡萄牙语"),
        new("it", "意大利语"),
        new("ar", "阿拉伯语")
    ];

    public static string GetDisplayName(string code)
    {
        return TargetOptions.FirstOrDefault(option =>
                   string.Equals(option.Code, code, StringComparison.OrdinalIgnoreCase))
               ?.DisplayName
               ?? code;
    }

    public static string ResolveTarget(string configuredTarget, string text)
    {
        if (!string.Equals(configuredTarget, Auto, StringComparison.OrdinalIgnoreCase))
        {
            return configuredTarget;
        }

        return ShouldTranslateIntoEnglish(text) ? "en" : "zh-Hans";
    }

    public static string ResolveForTask(
        string configuredTarget,
        TextProcessingMode mode,
        string text)
    {
        if (!string.Equals(configuredTarget, Auto, StringComparison.OrdinalIgnoreCase))
        {
            return configuredTarget;
        }

        if (mode == TextProcessingMode.Translate)
        {
            return ResolveTarget(configuredTarget, text);
        }

        if (KanaRegex().IsMatch(text))
        {
            return "ja";
        }
        if (HangulRegex().IsMatch(text))
        {
            return "ko";
        }
        if (HanRegex().IsMatch(text))
        {
            return "zh-Hans";
        }
        return "en";
    }

    public static bool ContainsCjk(string text)
    {
        return CjkRegex().IsMatch(text);
    }

    public static string GetDetectedLanguageName(string text)
    {
        if (KanaRegex().IsMatch(text))
        {
            return "日文";
        }

        if (HangulRegex().IsMatch(text))
        {
            return "韩文";
        }

        return HanRegex().IsMatch(text) ? "中文" : "英文";
    }

    public static string GetAutoDirectionDescription(
        string sourceText,
        string resolvedTarget)
    {
        return $"检测到{GetDetectedLanguageName(sourceText)} → " +
               (string.Equals(resolvedTarget, "en", StringComparison.OrdinalIgnoreCase)
                   ? "English"
                   : GetDisplayName(resolvedTarget));
    }

    public static string NormalizeText(string text)
    {
        return text.Replace("\r\n", "\n").Replace('\r', '\n').Trim();
    }

    private static bool ShouldTranslateIntoEnglish(string text)
    {
        // Japanese and Korean are not Chinese just because they contain Han characters.
        if (KanaRegex().IsMatch(text) || HangulRegex().IsMatch(text))
        {
            return false;
        }

        var hanCount = CountMatches(HanRegex(), text);
        if (hanCount == 0)
        {
            return false;
        }

        var latinCount = CountMatches(LatinRegex(), text);
        if (latinCount == 0)
        {
            return true;
        }

        // A single glyph or hidden Han character inside an English webpage card must not
        // flip the whole passage to English-to-English translation.
        var letterCount = hanCount + latinCount;
        if (hanCount == 1 && letterCount >= 4)
        {
            return false;
        }

        return hanCount * 100 >= letterCount * MinimumMixedTextHanPercentage;
    }

    private static int CountMatches(Regex regex, string text)
    {
        var count = 0;
        foreach (var _ in regex.EnumerateMatches(text))
        {
            count++;
        }

        return count;
    }

    [GeneratedRegex(@"[\p{IsCJKUnifiedIdeographs}\p{IsHiragana}\p{IsKatakana}\p{IsHangulSyllables}]")]
    private static partial Regex CjkRegex();

    [GeneratedRegex(@"[\p{IsCJKUnifiedIdeographs}]")]
    private static partial Regex HanRegex();

    [GeneratedRegex(@"[\p{IsHiragana}\p{IsKatakana}]")]
    private static partial Regex KanaRegex();

    [GeneratedRegex(@"[\p{IsHangulSyllables}]")]
    private static partial Regex HangulRegex();

    [GeneratedRegex(@"[A-Za-z]")]
    private static partial Regex LatinRegex();
}

