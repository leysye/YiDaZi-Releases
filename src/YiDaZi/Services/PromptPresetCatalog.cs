using YiDaZi.Models;

namespace YiDaZi.Services;

public static class PromptPresetCatalog
{
    public const string DefaultSuffix = "default";
    public const string CatalogVersion = "2026-11-04";

    public static IReadOnlyList<PromptPreset> CreateBuiltIns()
    {
        return
        [
            Create(
                TextProcessingMode.Translate,
                "专业翻译",
                "准确、自然，保留术语和格式",
                "将内容准确翻译为{target_language}，保持原意、语气、段落、Markdown、URL、代码和变量名，只输出译文。"),
            Create(
                TextProcessingMode.Translate,
                "忠实直译",
                "优先保留原句结构和术语",
                "将内容尽量忠实地翻译为{target_language}，优先保留原句结构和术语；只有直译完全不可理解时才调整语序。"),
            Create(
                TextProcessingMode.Translate,
                "自然流畅",
                "允许调整语序，使译文符合目标语言习惯",
                "将内容翻译为{target_language}，允许调整语序和句式以符合母语习惯，但不得改变事实、术语和格式。"),
            Create(
                TextProcessingMode.Explain,
                "技术专家解释",
                "说明概念、关系、影响和使用条件",
                "解释内容中的核心概念、上下文和实际影响。先给出一句话结论，再说明它是什么、在这里的具体含义、与相关概念的关系，以及重要风险或使用条件。"),
            Create(
                TextProcessingMode.Explain,
                "面向初学者",
                "使用类比和简单语言解释",
                "面向没有专业背景的读者解释内容。使用具体类比，解释陌生术语，并指出常见误解。"),
            Create(
                TextProcessingMode.Meaning,
                "语境含义",
                "说明字面义、语境义、语气和潜台词",
                "解释内容的字面含义、语境含义、语气、潜台词和歧义。明确区分原文事实与合理推断，避免过度解读。"),
            Create(
                TextProcessingMode.Meaning,
                "潜台词分析",
                "侧重态度、语气和言外之意",
                "分析内容可能传递的态度、情绪、直接程度和言外之意。证据不足时明确说明，不要过度推断。"),
            Create(
                TextProcessingMode.Summarize,
                "要点总结",
                "提取结论、依据、行动项和风险",
                "总结材料，分别输出核心结论、关键依据、行动项（如有）、风险或尚未解决的问题，不得添加材料中没有的信息。"),
            Create(
                TextProcessingMode.Summarize,
                "简短摘要",
                "适合卡片展示的简短摘要",
                "用不超过五个简洁要点总结材料，每个要点只表达一个独立信息。"),
            Create(
                TextProcessingMode.Answer,
                "基于资料回答",
                "严格依据资料，信息不足时明确说明",
                "只依据提供的资料回答问题。资料不足时明确说明缺少什么，不得补充资料外的事实。"),
            Create(
                TextProcessingMode.Answer,
                "严谨分析",
                "区分事实、推断和建议",
                "回答用户问题，并把回答区分为已知事实、合理推断和建议；可能时引用资料中的相关原文。"),
            Create(
                TextProcessingMode.Chat,
                "通用助手",
                "自然对话、直接回答、按需解释",
                "作为可靠的语言与知识助手直接回答用户问题。表达清晰，主动说明不确定性，不得编造事实。"),
            Create(
                TextProcessingMode.Chat,
                "严谨分析",
                "区分事实、假设、风险和结论",
                "严谨分析用户的问题，明确区分已知事实、假设、风险和结论。"),
            Create(
                TextProcessingMode.Polish,
                "改善表达",
                "提升语法、清晰度、流畅度和自然度",
                "改善语法、清晰度、流畅度和自然度，不得改变原意。"),
            Create(
                TextProcessingMode.Rewrite,
                "清晰改写",
                "保留信息，改善结构和表达",
                "在不改变事实和完整信息的前提下，改善内容结构、逻辑和表达。"),
            Create(
                TextProcessingMode.Expand,
                "合理扩写",
                "保持原意，补充合理细节",
                "保持原意和核心信息，只补充与内容一致的合理细节。")
        ];
    }

    public static bool EnsureBuiltIns(UnifiedApiSettings configuration)
    {
        configuration.PromptPresets ??= [];
        var changed = false;
        foreach (var builtIn in CreateBuiltIns())
        {
            var existing = configuration.PromptPresets.FirstOrDefault(preset =>
                string.Equals(preset.Id, builtIn.Id, StringComparison.Ordinal));
            if (existing is null)
            {
                configuration.PromptPresets.Add(builtIn);
                changed = true;
                continue;
            }

            if (!string.Equals(existing.Name, builtIn.Name, StringComparison.Ordinal) ||
                !string.Equals(existing.Description, builtIn.Description, StringComparison.Ordinal) ||
                !string.Equals(existing.Template, builtIn.Template, StringComparison.Ordinal) ||
                !string.Equals(existing.Version, CatalogVersion, StringComparison.Ordinal))
            {
                existing.Name = builtIn.Name;
                existing.Description = builtIn.Description;
                existing.Template = builtIn.Template;
                existing.IsBuiltIn = true;
                existing.Version = CatalogVersion;
                changed = true;
            }
        }

        return changed;
    }

    public static IReadOnlyList<PromptPreset> GetPresets(
        AppSettings settings,
        TextProcessingMode mode)
    {
        var task = ModelCapabilities.FromMode(mode);
        return settings.ApiConfiguration.PromptPresets
            .Where(preset => string.Equals(
                preset.Task,
                task,
                StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(preset => preset.IsDefault)
            .ThenByDescending(preset => preset.IsBuiltIn)
            .ThenBy(preset => preset.Name, StringComparer.CurrentCulture)
            .ToList();
    }

    public static PromptPreset? Resolve(
        AppSettings settings,
        TranslationRequest request)
    {
        var presets = GetPresets(settings, request.Mode);
        if (!string.IsNullOrWhiteSpace(request.PromptPresetId))
        {
            var selected = presets.FirstOrDefault(preset =>
                string.Equals(
                    preset.Id,
                    request.PromptPresetId,
                    StringComparison.Ordinal));
            if (selected is not null)
            {
                return selected;
            }
        }

        return presets.FirstOrDefault(preset => preset.IsDefault)
               ?? presets.FirstOrDefault();
    }

    public static string ExpandTemplate(
        string template,
        TranslationRequest request,
        string text)
    {
        return template
            .Replace("{source_text}", text, StringComparison.Ordinal)
            .Replace(
                "{target_language}",
                LanguageCatalog.GetDisplayName(request.TargetLanguage),
                StringComparison.Ordinal)
            .Replace("{tone}", request.Tone, StringComparison.Ordinal)
            .Replace("{question}", request.UserQuestion ?? string.Empty, StringComparison.Ordinal);
    }

    private static PromptPreset Create(
        TextProcessingMode mode,
        string name,
        string description,
        string template)
    {
        var task = ModelCapabilities.FromMode(mode);
        return new PromptPreset
        {
            Id = $"builtin-{task}-{Slug(name)}",
            Task = task,
            Name = name,
            Description = description,
            Template = template,
            IsBuiltIn = true,
            Version = CatalogVersion,
            IsDefault = string.Equals(
                name,
                mode switch
                {
                    TextProcessingMode.Translate => "专业翻译",
                    TextProcessingMode.Explain => "技术专家解释",
                    TextProcessingMode.Meaning => "语境含义",
                    TextProcessingMode.Summarize => "要点总结",
                    TextProcessingMode.Answer => "基于资料回答",
                    TextProcessingMode.Chat => "通用助手",
                    TextProcessingMode.Polish => "改善表达",
                    TextProcessingMode.Rewrite => "清晰改写",
                    TextProcessingMode.Expand => "合理扩写",
                    _ => string.Empty
                },
                StringComparison.Ordinal)
        };
    }

    private static string Slug(string name)
    {
        return name switch
        {
            "专业翻译" => "professional",
            "忠实直译" => "literal",
            "自然流畅" => "natural",
            "技术专家解释" => "technical",
            "面向初学者" => "beginner",
            "语境含义" => "context",
            "潜台词分析" => "implication",
            "要点总结" => "key-points",
            "简短摘要" => "brief",
            "基于资料回答" => "grounded",
            "严谨分析" => "rigorous",
            "通用助手" => "general",
            "改善表达" => "clarity",
            "清晰改写" => "clear",
            "合理扩写" => "reasonable",
            _ => Guid.NewGuid().ToString("N")
        };
    }
}
