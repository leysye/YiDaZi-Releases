using YiDaZi.Models;

namespace YiDaZi.Services;

public static class AdditionalPromptResolver
{
    public static string ResolveGeneral(
        AppSettings settings,
        string? modelProfileId)
    {
        var values = new List<string>();
        AddIfNotEmpty(values, settings.Prompts.GeneralAdditionalPrompt);
        if (!string.IsNullOrWhiteSpace(modelProfileId) &&
            settings.Prompts.ModelAdditionalPrompts.TryGetValue(
                modelProfileId,
                out var modelPrompt))
        {
            AddIfNotEmpty(values, modelPrompt);
        }

        return string.Join(Environment.NewLine, values);
    }

    public static PromptSettings CreateScoped(
        AppSettings settings,
        ResolvedModelRoute route,
        bool forOllama)
    {
        return new PromptSettings
        {
            Initialized = settings.Prompts.Initialized,
            GeneralAdditionalPrompt = ResolveGeneral(settings, route.Model.Id),
            HyMt2AdditionalPrompt = settings.Prompts.HyMt2AdditionalPrompt,
            ModelAdditionalPrompts = new Dictionary<string, string>(
                settings.Prompts.ModelAdditionalPrompts,
                StringComparer.Ordinal)
        };
    }

    private static void AddIfNotEmpty(List<string> values, string? value)
    {
        if (!string.IsNullOrWhiteSpace(value))
        {
            values.Add(value.Trim());
        }
    }
}
