using YiDaZi.Models;

namespace YiDaZi.Services;

public sealed record ResolvedModelRoute(
    ApiServiceProfile Service,
    ModelProfile Model,
    TaskModelRoute? Route,
    PromptPreset? PromptPreset);

public static class UnifiedModelRouteResolver
{
    public static ResolvedModelRoute? ResolveById(
        AppSettings settings,
        string? modelProfileId,
        TextProcessingMode mode,
        string? promptPresetId = null)
    {
        if (string.IsNullOrWhiteSpace(modelProfileId))
        {
            return Resolve(settings, mode, promptPresetId);
        }

        var model = settings.ApiConfiguration.Models.FirstOrDefault(item =>
            string.Equals(item.Id, modelProfileId, StringComparison.OrdinalIgnoreCase) &&
            item.IsEnabled);
        if (model is null ||
            !model.Supports(ModelCapabilities.FromMode(mode)))
        {
            return Resolve(settings, mode, promptPresetId);
        }

        var service = settings.ApiConfiguration.Services.FirstOrDefault(item =>
            string.Equals(item.Id, model.ServiceId, StringComparison.OrdinalIgnoreCase) &&
            item.IsEnabled &&
            item.IsConfigured);
        if (service is null)
        {
            return Resolve(settings, mode, promptPresetId);
        }

        var task = ModelCapabilities.FromMode(mode);
        var configuredRoute = settings.ApiConfiguration.TaskRoutes.FirstOrDefault(item =>
            string.Equals(item.Task, task, StringComparison.OrdinalIgnoreCase));
        var preset = settings.ApiConfiguration.PromptPresets.FirstOrDefault(item =>
                         string.Equals(item.Id, promptPresetId, StringComparison.Ordinal))
                     ?? settings.ApiConfiguration.PromptPresets
                         .Where(item => string.Equals(
                             item.Task,
                             task,
                             StringComparison.OrdinalIgnoreCase))
                         .OrderByDescending(item => item.IsDefault)
                         .FirstOrDefault();
        return new ResolvedModelRoute(service, model, configuredRoute, preset);
    }

    public static ResolvedModelRoute? Resolve(
        AppSettings settings,
        TextProcessingMode mode,
        string? promptPresetId = null)
    {
        var configuration = settings.ApiConfiguration;
        if (!configuration.Initialized)
        {
            return null;
        }

        var task = ModelCapabilities.FromMode(mode);
        TaskModelRoute? route = configuration.TaskRoutes.FirstOrDefault(item =>
            string.Equals(item.Task, task, StringComparison.OrdinalIgnoreCase));

        var modelId = route?.PrimaryModelId;
        if (string.IsNullOrWhiteSpace(modelId))
        {
            modelId = mode == TextProcessingMode.Translate
                ? configuration.TranslationModelId
                : configuration.PrimaryModelId;
        }

        var model = configuration.Models.FirstOrDefault(item =>
            string.Equals(item.Id, modelId, StringComparison.OrdinalIgnoreCase) &&
            item.IsEnabled);
        if (model is null || !model.Supports(task))
        {
            return null;
        }

        var service = configuration.Services.FirstOrDefault(item =>
            string.Equals(item.Id, model.ServiceId, StringComparison.OrdinalIgnoreCase) &&
            item.IsEnabled &&
            item.IsConfigured);
        if (service is null)
        {
            return null;
        }

        PromptPreset? preset = null;
        var effectivePresetId = promptPresetId ?? route?.PromptPresetId;
        if (!string.IsNullOrWhiteSpace(effectivePresetId))
        {
            preset = configuration.PromptPresets.FirstOrDefault(item =>
                string.Equals(item.Id, effectivePresetId, StringComparison.Ordinal));
        }

        preset ??= configuration.PromptPresets
            .Where(item => string.Equals(item.Task, task, StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(item => item.IsDefault)
            .FirstOrDefault();
        return new ResolvedModelRoute(service, model, route, preset);
    }

    public static IReadOnlyList<ModelProfile> GetModelsForTask(
        AppSettings settings,
        TextProcessingMode mode)
    {
        var capability = ModelCapabilities.FromMode(mode);
        var enabledServices = settings.ApiConfiguration.Services
            .Where(service => service.IsEnabled && service.IsConfigured)
            .Select(service => service.Id)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        return settings.ApiConfiguration.Models
            .Where(model =>
                model.IsEnabled &&
                enabledServices.Contains(model.ServiceId) &&
                model.Supports(capability))
            .ToList();
    }

    public static ResolvedModelRoute? TryResolveFallback(
        AppSettings settings,
        ResolvedModelRoute route,
        TextProcessingMode mode)
    {
        var fallbackModelId = route.Route?.FallbackModelId;
        if (string.IsNullOrWhiteSpace(fallbackModelId) ||
            string.Equals(
                fallbackModelId,
                route.Model.Id,
                StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        var fallbackModel = settings.ApiConfiguration.Models.FirstOrDefault(model =>
            string.Equals(
                model.Id,
                fallbackModelId,
                StringComparison.OrdinalIgnoreCase) &&
            model.IsEnabled &&
            model.Supports(ModelCapabilities.FromMode(mode)));
        var fallbackService = fallbackModel is null
            ? null
            : settings.ApiConfiguration.Services.FirstOrDefault(service =>
                string.Equals(
                    service.Id,
                    fallbackModel.ServiceId,
                    StringComparison.OrdinalIgnoreCase) &&
                service.IsEnabled &&
                service.IsConfigured);
        if (fallbackModel is null || fallbackService is null)
        {
            return null;
        }

        var fallbackRoute = new TaskModelRoute
        {
            Task = route.Route?.Task ?? ModelCapabilities.FromMode(mode),
            PrimaryModelId = fallbackModel.Id,
            FallbackModelId = string.Empty,
            PromptPresetId = route.Route?.PromptPresetId ?? string.Empty,
            OutputLanguage = route.Route?.OutputLanguage ?? LanguageCatalog.Auto,
            Tone = route.Route?.Tone ?? string.Empty
        };
        return new ResolvedModelRoute(
            fallbackService,
            fallbackModel,
            fallbackRoute,
            route.PromptPreset);
    }
}
