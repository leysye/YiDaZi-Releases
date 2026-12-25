using YiDaZi.Models;

namespace YiDaZi.Services;

public sealed record SelectionActionOption(
    string Code,
    string DisplayName,
    string Description);

public static class SelectionActionCatalog
{
    public static IReadOnlyList<SelectionActionOption> All { get; } =
    [
        new(SelectionActionCodes.Translate, "翻译", "使用当前翻译模型翻译选区"),
        new(SelectionActionCodes.Explain, "解释", "解释概念、背景和影响"),
        new(SelectionActionCodes.Summarize, "总结", "提取要点、行动项和风险"),
        new(SelectionActionCodes.Chat, "聊天", "带入选区进入聊天"),
        new(SelectionActionCodes.Polish, "润色", "改善表达但不改变原意"),
        new(SelectionActionCodes.Rewrite, "改写", "保留信息并改善结构"),
        new(SelectionActionCodes.Expand, "扩写", "保持原意并补充合理细节"),
        new(SelectionActionCodes.Speak, "朗读", "朗读当前选区"),
        new(SelectionActionCodes.Copy, "复制", "复制当前选区"),
        new(SelectionActionCodes.ExcludeApplication, "排除此应用", "以后不在当前应用中触发选区工具")
    ];

    public static IReadOnlyList<string> DefaultCodes { get; } =
    [
        SelectionActionCodes.Translate,
        SelectionActionCodes.Explain,
        SelectionActionCodes.Summarize,
        SelectionActionCodes.Chat,
        SelectionActionCodes.Speak,
        SelectionActionCodes.Copy,
        SelectionActionCodes.ExcludeApplication
    ];

    public static IReadOnlyList<string> Normalize(IEnumerable<string>? configured)
    {
        var valid = All.Select(action => action.Code)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var ordered = (configured ?? [])
            .Where(valid.Contains)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        return ordered.Count == 0 ? DefaultCodes : ordered;
    }

    public static string GetDisplayName(string code)
    {
        return All.FirstOrDefault(action =>
                   string.Equals(action.Code, code, StringComparison.OrdinalIgnoreCase))
               ?.DisplayName ?? code;
    }
}
