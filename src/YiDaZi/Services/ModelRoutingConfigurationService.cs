using YiDaZi.Models;

namespace YiDaZi.Services;

public sealed record ModelRouteSelection(
    TextProcessingMode Mode,
    string ModelId,
    string PromptPresetId,
    string OutputLanguage,
    string Tone);

public static class ModelRoutingConfigurationService
{
    public static bool Normalize(AppSettings settings)
    {
        var configuration = settings.ApiConfiguration;
        if (!configuration.Initialized)
        {
            return false;
        }

        var changed = false;
        configuration.Services ??= [];
        configuration.Models ??= [];
        configuration.TaskRoutes ??= [];
        configuration.PromptPresets ??= [];

        var enabledServices = configuration.Services
            .Where(service => service.IsEnabled && service.IsConfigured)
            .Select(service => service.Id)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        foreach (var mode in Enum.GetValues<TextProcessingMode>())
        {
            var task = ModelCapabilities.FromMode(mode);
            var route = configuration.TaskRoutes.FirstOrDefault(item =>
                string.Equals(item.Task, task, StringComparison.OrdinalIgnoreCase));
            if (route is null)
            {
                route = new TaskModelRoute
                {
                    Task = task,
                    PrimaryModelId = FindDefaultModelId(
                        configuration,
                        enabledServices,
                        mode) ?? string.Empty,
                    OutputLanguage = mode == TextProcessingMode.Translate
                        ? LanguageCatalog.Auto
                        : settings.DefaultTargetLanguage,
                    Tone = settings.DefaultTone
                };
                configuration.TaskRoutes.Add(route);
                changed = true;
            }

            var webAccessMode = WebAccessModes.Normalize(route.WebAccessMode);
            if (!WebAccessModes.IsEnabled(webAccessMode) &&
                route.WebAccessEnabled)
            {
                webAccessMode = WebAccessModes.Always;
            }
            if (!string.Equals(
                    route.WebAccessMode,
                    webAccessMode,
                    StringComparison.Ordinal))
            {
                route.WebAccessMode = webAccessMode;
                changed = true;
            }
            if (route.WebAccessEnabled != WebAccessModes.IsEnabled(webAccessMode))
            {
                route.WebAccessEnabled = WebAccessModes.IsEnabled(webAccessMode);
                changed = true;
            }

            var defaultPreset = PromptPresetCatalog.GetPresets(settings, mode)
                .FirstOrDefault(preset => preset.IsDefault)
                ?? PromptPresetCatalog.GetPresets(settings, mode).FirstOrDefault();
            if (string.IsNullOrWhiteSpace(route.PromptPresetId) ||
                !configuration.PromptPresets.Any(preset =>
                    string.Equals(
                        preset.Id,
                        route.PromptPresetId,
                        StringComparison.Ordinal) &&
                    string.Equals(
                        preset.Task,
                        task,
                        StringComparison.OrdinalIgnoreCase)))
            {
                var presetId = defaultPreset?.Id ?? string.Empty;
                if (!string.Equals(route.PromptPresetId, presetId, StringComparison.Ordinal))
                {
                    route.PromptPresetId = presetId;
                    changed = true;
                }
            }

            if (string.IsNullOrWhiteSpace(route.OutputLanguage))
            {
                route.OutputLanguage = mode == TextProcessingMode.Translate
                    ? LanguageCatalog.Auto
                    : settings.DefaultTargetLanguage;
                changed = true;
            }

            if (string.IsNullOrWhiteSpace(route.Tone))
            {
                route.Tone = settings.DefaultTone;
                changed = true;
            }
        }

        var translationRoute = FindRoute(configuration, TextProcessingMode.Translate);
        var primaryRoute = FindRoute(configuration, TextProcessingMode.Explain)
                           ?? FindRoute(configuration, TextProcessingMode.Chat);

        if (configuration.ExpertMode)
        {
            if (!string.IsNullOrWhiteSpace(translationRoute?.PrimaryModelId) &&
                !string.Equals(
                    configuration.TranslationModelId,
                    translationRoute.PrimaryModelId,
                    StringComparison.Ordinal))
            {
                configuration.TranslationModelId = translationRoute.PrimaryModelId;
                changed = true;
            }

            if (!string.IsNullOrWhiteSpace(primaryRoute?.PrimaryModelId) &&
                !string.Equals(
                    configuration.PrimaryModelId,
                    primaryRoute.PrimaryModelId,
                    StringComparison.Ordinal))
            {
                configuration.PrimaryModelId = primaryRoute.PrimaryModelId;
                changed = true;
            }

            var expertFallback = ResolveGlobalFallback(
                configuration,
                enabledServices,
                translationRoute,
                primaryRoute);
            if (!string.Equals(
                    configuration.FallbackModelId,
                    expertFallback,
                    StringComparison.Ordinal))
            {
                configuration.FallbackModelId = expertFallback;
                changed = true;
            }

            foreach (var route in configuration.TaskRoutes)
            {
                if (!string.Equals(
                        route.FallbackModelId,
                        configuration.FallbackModelId,
                        StringComparison.Ordinal))
                {
                    route.FallbackModelId = configuration.FallbackModelId;
                    changed = true;
                }
            }
        }
        else
        {
            var primaryModelId = ResolveSimplePrimaryModelId(
                configuration,
                enabledServices,
                primaryRoute);
            var translationModelId = ResolveSimpleTranslationModelId(
                configuration,
                enabledServices,
                translationRoute);
            var fallbackModelId = ResolveGlobalFallback(
                configuration,
                enabledServices,
                translationRoute,
                primaryRoute,
                primaryModelId);

            changed |= SetIfDifferent(
                configuration.PrimaryModelId,
                primaryModelId,
                value => configuration.PrimaryModelId = value);
            changed |= SetIfDifferent(
                configuration.TranslationModelId,
                translationModelId,
                value => configuration.TranslationModelId = value);
            changed |= SetIfDifferent(
                configuration.FallbackModelId,
                fallbackModelId,
                value => configuration.FallbackModelId = value);

            foreach (var route in configuration.TaskRoutes)
            {
                var modelId = string.Equals(
                    route.Task,
                    ModelCapabilities.Translate,
                    StringComparison.OrdinalIgnoreCase)
                    ? translationModelId
                    : primaryModelId;
                changed |= SetIfDifferent(
                    route.PrimaryModelId,
                    modelId,
                    value => route.PrimaryModelId = value);
                changed |= SetIfDifferent(
                    route.FallbackModelId,
                    fallbackModelId,
                    value => route.FallbackModelId = value);
            }
        }

        return changed;
    }

    public static void ApplySimple(
        AppSettings settings,
        string primaryModelId,
        string translationModelId,
        string fallbackModelId)
    {
        var configuration = settings.ApiConfiguration;
        ValidateModel(
            settings,
            primaryModelId,
            TextProcessingMode.Explain,
            "主模型");
        ValidateModel(
            settings,
            translationModelId,
            TextProcessingMode.Translate,
            "翻译模型");
        ValidateOptionalConfiguredModel(
            settings,
            fallbackModelId,
            "备用模型");

        configuration.ExpertMode = false;
        configuration.PrimaryModelId = primaryModelId;
        configuration.TranslationModelId = translationModelId;
        configuration.FallbackModelId = fallbackModelId;

        foreach (var mode in Enum.GetValues<TextProcessingMode>())
        {
            var route = GetOrCreateRoute(configuration, mode);
            route.PrimaryModelId = mode == TextProcessingMode.Translate
                ? translationModelId
                : primaryModelId;
            route.FallbackModelId = fallbackModelId;
            route.PromptPresetId = PromptPresetCatalog.GetPresets(settings, mode)
                .FirstOrDefault(preset => preset.IsDefault)?.Id ?? string.Empty;
            route.OutputLanguage = mode == TextProcessingMode.Translate
                ? LanguageCatalog.Auto
                : settings.DefaultTargetLanguage;
            route.Tone = settings.DefaultTone;
        }

        Normalize(settings);
    }

    public static void ApplyExpert(
        AppSettings settings,
        IReadOnlyCollection<ModelRouteSelection> selections,
        string fallbackModelId)
    {
        var configuration = settings.ApiConfiguration;
        var selectedByMode = selections.ToDictionary(selection => selection.Mode);
        if (selectedByMode.Count != selections.Count)
        {
            throw new InvalidOperationException("专家任务路由中存在重复任务。");
        }

        ValidateOptionalConfiguredModel(
            settings,
            fallbackModelId,
            "备用模型");

        foreach (var selection in selections)
        {
            ValidateModel(settings, selection.ModelId, selection.Mode, "任务模型");
            var presets = PromptPresetCatalog.GetPresets(settings, selection.Mode);
            if (!string.IsNullOrWhiteSpace(selection.PromptPresetId) &&
                !presets.Any(preset =>
                    string.Equals(
                        preset.Id,
                        selection.PromptPresetId,
                        StringComparison.Ordinal)))
            {
                throw new InvalidOperationException(
                    $"“{TextTaskCatalog.GetTaskName(selection.Mode)}”选择了不属于该任务的提示词方案。");
            }
        }

        configuration.ExpertMode = true;
        configuration.FallbackModelId = fallbackModelId;
        foreach (var selection in selections)
        {
            var route = GetOrCreateRoute(configuration, selection.Mode);
            route.PrimaryModelId = selection.ModelId;
            route.FallbackModelId = fallbackModelId;
            route.PromptPresetId = selection.PromptPresetId ??
                                   PromptPresetCatalog.GetPresets(settings, selection.Mode)
                                       .FirstOrDefault(preset => preset.IsDefault)?.Id ??
                                   string.Empty;
            route.OutputLanguage = string.IsNullOrWhiteSpace(selection.OutputLanguage)
                ? selection.Mode == TextProcessingMode.Translate
                    ? LanguageCatalog.Auto
                    : settings.DefaultTargetLanguage
                : selection.OutputLanguage;
            route.Tone = string.IsNullOrWhiteSpace(selection.Tone)
                ? settings.DefaultTone
                : selection.Tone;
        }

        configuration.TranslationModelId = selectedByMode[TextProcessingMode.Translate].ModelId;
        configuration.PrimaryModelId = selectedByMode[TextProcessingMode.Explain].ModelId;
        Normalize(settings);
    }

    public static void ResetToRecommended(AppSettings settings)
    {
        var configuration = settings.ApiConfiguration;
        var enabledServices = configuration.Services
            .Where(service => service.IsEnabled && service.IsConfigured)
            .Select(service => service.Id)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var generalModels = configuration.Models
            .Where(model =>
                model.IsEnabled &&
                enabledServices.Contains(model.ServiceId) &&
                model.Supports(ModelCapabilities.Chat) &&
                model.Supports(ModelCapabilities.Explain))
            .ToList();
        var primary = generalModels
                          .OrderBy(model => IsLocalModel(configuration, model) ? 0 : 1)
                          .ThenBy(model => model.DisplayName, StringComparer.CurrentCulture)
                          .FirstOrDefault()
                      ?? throw new InvalidOperationException("缺少可用的通用模型。");
        var translation = configuration.Models
                              .Where(model =>
                                  model.IsEnabled &&
                                  enabledServices.Contains(model.ServiceId) &&
                                  model.Supports(ModelCapabilities.Translate))
                              .OrderBy(model =>
                                  model.Supports(ModelCapabilities.Chat) ? 2 :
                                  IsLocalModel(configuration, model) ? 0 : 1)
                              .ThenBy(model => model.DisplayName, StringComparer.CurrentCulture)
                              .FirstOrDefault()
                          ?? throw new InvalidOperationException("缺少可用的翻译模型。");
        var fallback = generalModels
                           .Where(model =>
                               !string.Equals(
                                   model.Id,
                                   primary.Id,
                                   StringComparison.Ordinal))
                           .OrderBy(model =>
                               IsLocalModel(configuration, model) ? 0 : 1)
                           .ThenBy(model => model.DisplayName, StringComparer.CurrentCulture)
                           .FirstOrDefault();

        ApplySimple(
            settings,
            primary.Id,
            translation.Id,
            fallback?.Id ?? string.Empty);
    }

    public static string? GetCompatibilityWarning(
        AppSettings settings,
        string modelId,
        TextProcessingMode mode,
        string roleLabel)
    {
        if (mode == TextProcessingMode.Translate)
        {
            return null;
        }

        var model = settings.ApiConfiguration.Models.FirstOrDefault(item =>
            string.Equals(item.Id, modelId, StringComparison.OrdinalIgnoreCase));
        if (model is null ||
            !HyMt2PromptBuilder.IsTencentHyMt2Model(model.ModelId))
        {
            return null;
        }

        return $"{roleLabel}“{model.DisplayName}”当前属于翻译专用策略，" +
               "但已允许它尝试通用文本生成。" +
               "实测能够生成总结和解释，但可能漏项或误解专业语境，通用任务质量不保证。";
    }

    private static string ResolveSimplePrimaryModelId(
        UnifiedApiSettings configuration,
        IReadOnlySet<string> enabledServices,
        TaskModelRoute? primaryRoute)
    {
        return FirstValidModelId(
                   configuration,
                   enabledServices,
                   TextProcessingMode.Explain,
                   primaryRoute?.PrimaryModelId,
                   configuration.PrimaryModelId)
               ?? FindDefaultModelId(
                   configuration,
                   enabledServices,
                   TextProcessingMode.Explain)
               ?? string.Empty;
    }

    private static string ResolveSimpleTranslationModelId(
        UnifiedApiSettings configuration,
        IReadOnlySet<string> enabledServices,
        TaskModelRoute? translationRoute)
    {
        return FirstValidModelId(
                   configuration,
                   enabledServices,
                   TextProcessingMode.Translate,
                   translationRoute?.PrimaryModelId,
                   configuration.TranslationModelId)
               ?? FindDefaultModelId(
                   configuration,
                   enabledServices,
                   TextProcessingMode.Translate)
               ?? string.Empty;
    }

    private static string ResolveGlobalFallback(
        UnifiedApiSettings configuration,
        IReadOnlySet<string> enabledServices,
        TaskModelRoute? translationRoute,
        TaskModelRoute? primaryRoute,
        string? excludedModelId = null)
    {
        foreach (var candidate in new[]
                 {
                     configuration.FallbackModelId,
                     translationRoute?.FallbackModelId,
                     primaryRoute?.FallbackModelId
                 })
        {
            if (IsConfiguredModelValid(
                    configuration,
                    enabledServices,
                    candidate))
            {
                return candidate!;
            }
        }

        if (string.IsNullOrWhiteSpace(excludedModelId))
        {
            return string.Empty;
        }

        return configuration.Models
                   .Where(model =>
                       model.IsEnabled &&
                       enabledServices.Contains(model.ServiceId) &&
                       !string.Equals(
                           model.Id,
                           excludedModelId,
                           StringComparison.OrdinalIgnoreCase) &&
                       model.Supports(ModelCapabilities.Explain) &&
                       model.Supports(ModelCapabilities.Translate))
                   .OrderBy(model =>
                       IsLocalModel(configuration, model) ? 0 : 1)
                   .ThenBy(model => model.DisplayName, StringComparer.CurrentCulture)
                   .Select(model => model.Id)
                   .FirstOrDefault()
               ?? string.Empty;
    }

    private static string? FirstValidModelId(
        UnifiedApiSettings configuration,
        IReadOnlySet<string> enabledServices,
        TextProcessingMode mode,
        params string?[] candidates)
    {
        foreach (var candidate in candidates)
        {
            if (IsModelValid(configuration, enabledServices, candidate, mode))
            {
                return candidate;
            }
        }

        return null;
    }

    private static string? FindDefaultModelId(
        UnifiedApiSettings configuration,
        IReadOnlySet<string> enabledServices,
        TextProcessingMode mode)
    {
        return configuration.Models
            .Where(model =>
                model.IsEnabled &&
                enabledServices.Contains(model.ServiceId) &&
                model.Supports(ModelCapabilities.FromMode(mode)))
            .OrderBy(model =>
                mode == TextProcessingMode.Translate &&
                !model.Supports(ModelCapabilities.Chat)
                    ? 0
                    : model.Supports(ModelCapabilities.Chat) ? 0 : 1)
            .ThenBy(model => model.DisplayName, StringComparer.CurrentCulture)
            .Select(model => model.Id)
            .FirstOrDefault();
    }

    private static bool IsModelValid(
        UnifiedApiSettings configuration,
        IReadOnlySet<string> enabledServices,
        string? modelId,
        TextProcessingMode mode)
    {
        if (string.IsNullOrWhiteSpace(modelId))
        {
            return false;
        }

        var model = configuration.Models.FirstOrDefault(item =>
            string.Equals(item.Id, modelId, StringComparison.OrdinalIgnoreCase));
        return model is not null &&
               model.IsEnabled &&
               enabledServices.Contains(model.ServiceId) &&
               model.Supports(ModelCapabilities.FromMode(mode));
    }

    private static bool IsConfiguredModelValid(
        UnifiedApiSettings configuration,
        IReadOnlySet<string> enabledServices,
        string? modelId)
    {
        if (string.IsNullOrWhiteSpace(modelId))
        {
            return false;
        }

        var model = configuration.Models.FirstOrDefault(item =>
            string.Equals(item.Id, modelId, StringComparison.OrdinalIgnoreCase));
        return model is not null &&
               model.IsEnabled &&
               enabledServices.Contains(model.ServiceId);
    }

    private static void ValidateModel(
        AppSettings settings,
        string modelId,
        TextProcessingMode mode,
        string label)
    {
        var configuration = settings.ApiConfiguration;
        var enabledServices = configuration.Services
            .Where(service => service.IsEnabled && service.IsConfigured)
            .Select(service => service.Id)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var model = configuration.Models.FirstOrDefault(item =>
            string.Equals(item.Id, modelId, StringComparison.OrdinalIgnoreCase));
        if (model is null)
        {
            throw new InvalidOperationException(
                $"{label}对应的模型不存在，请重新选择。");
        }
        if (!model.IsEnabled)
        {
            throw new InvalidOperationException(
                $"{label}“{model.DisplayName}”已停用，请先启用或重新选择。");
        }
        if (!enabledServices.Contains(model.ServiceId))
        {
            throw new InvalidOperationException(
                $"{label}“{model.DisplayName}”所属服务未启用或未配置完成。");
        }
        if (!model.Supports(ModelCapabilities.FromMode(mode)))
        {
            if (HyMt2PromptBuilder.IsTencentHyMt2Model(model.ModelId))
            {
                throw new InvalidOperationException(
                    $"{label}“{model.DisplayName}”当前按翻译专用策略运行，" +
                    $"未启用“{TextTaskCatalog.GetTaskName(mode)}”任务能力。" +
                    "它能够生成文本，但通用任务质量不保证；请选择通用模型。");
            }
            throw new InvalidOperationException(
                $"{label}“{model.DisplayName}”不支持“{TextTaskCatalog.GetTaskName(mode)}”任务，请重新选择。");
        }
    }

    private static void ValidateOptionalConfiguredModel(
        AppSettings settings,
        string fallbackModelId,
        string label)
    {
        if (string.IsNullOrWhiteSpace(fallbackModelId))
        {
            return;
        }

        var configuration = settings.ApiConfiguration;
        var enabledServices = configuration.Services
            .Where(service => service.IsEnabled && service.IsConfigured)
            .Select(service => service.Id)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var model = configuration.Models.FirstOrDefault(item =>
            string.Equals(
                item.Id,
                fallbackModelId,
                StringComparison.OrdinalIgnoreCase));
        if (model is null)
        {
            throw new InvalidOperationException(
                $"{label}对应的模型不存在，请重新选择。");
        }
        if (!model.IsEnabled)
        {
            throw new InvalidOperationException(
                $"{label}“{model.DisplayName}”已停用，请先启用或重新选择。");
        }
        if (!enabledServices.Contains(model.ServiceId))
        {
            throw new InvalidOperationException(
                $"{label}“{model.DisplayName}”所属服务未启用或未配置完成。");
        }
    }

    private static TaskModelRoute FindRoute(
        UnifiedApiSettings configuration,
        TextProcessingMode mode)
    {
        var task = ModelCapabilities.FromMode(mode);
        return configuration.TaskRoutes.First(route =>
            string.Equals(route.Task, task, StringComparison.OrdinalIgnoreCase));
    }

    private static TaskModelRoute GetOrCreateRoute(
        UnifiedApiSettings configuration,
        TextProcessingMode mode)
    {
        var task = ModelCapabilities.FromMode(mode);
        var route = configuration.TaskRoutes.FirstOrDefault(item =>
            string.Equals(item.Task, task, StringComparison.OrdinalIgnoreCase));
        if (route is not null)
        {
            return route;
        }

        route = new TaskModelRoute { Task = task };
        configuration.TaskRoutes.Add(route);
        return route;
    }

    private static bool IsLocalModel(
        UnifiedApiSettings configuration,
        ModelProfile model)
    {
        return configuration.Services.Any(service =>
            service.IsEnabled &&
            string.Equals(service.Id, model.ServiceId, StringComparison.Ordinal) &&
            service.Kind == ApiServiceKinds.Ollama);
    }

    private static bool SetIfDifferent(
        string currentValue,
        string nextValue,
        Action<string> apply)
    {
        if (string.Equals(currentValue, nextValue, StringComparison.Ordinal))
        {
            return false;
        }

        apply(nextValue);
        return true;
    }
}
