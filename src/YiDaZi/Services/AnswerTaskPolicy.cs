namespace YiDaZi.Services;

public static class AnswerTaskPolicy
{
    private static readonly string[] QuestionMarkers =
    [
        "吗", "什么", "如何", "为什么", "哪些", "多少", "怎么",
        "是否", "能否", "请问", "昨天", "今天", "最新", "新闻",
        "what", "how", "why", "which", "latest", "yesterday", "news"
    ];

    public static string BuildQuestion(string text)
    {
        if (text.Length <= 300 &&
            (text.Contains('?') ||
             text.Contains('？') ||
             QuestionMarkers.Any(marker =>
                 text.Contains(marker, StringComparison.OrdinalIgnoreCase))))
        {
            return text;
        }

        return "请基于这段资料回答其核心问题。";
    }
}
