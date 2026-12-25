using YiDaZi.Models;

namespace YiDaZi.Services;

public sealed record HyMt2RuntimeProfile(
    string ModelId,
    string BaseUrl,
    int ContextTokens,
    int KeepAliveMinutes);

public static class HyMt2RuntimeCatalog
{
    public static HyMt2RuntimeProfile Resolve(AppSettings settings)
    {
        if (!string.IsNullOrWhiteSpace(settings.Offline.PreloadModelId))
        {
            var preferred = settings.ApiConfiguration.Models.FirstOrDefault(model =>
                string.Equals(
                    model.Id,
                    settings.Offline.PreloadModelId,
                    StringComparison.OrdinalIgnoreCase) &&
                model.IsEnabled);
            var preferredService = preferred is null
                ? null
                : settings.ApiConfiguration.Services.FirstOrDefault(service =>
                    string.Equals(
                        service.Id,
                        preferred.ServiceId,
                        StringComparison.OrdinalIgnoreCase) &&
                    service.IsEnabled &&
                    service.Kind == ApiServiceKinds.Ollama);
            if (preferred is not null && preferredService is not null)
            {
                return CreateProfile(preferredService, preferred);
            }
        }

        var route = UnifiedModelRouteResolver.Resolve(
            settings,
            TextProcessingMode.Translate);
        if (route is not null &&
            route.Service.Kind == ApiServiceKinds.Ollama)
        {
            return CreateProfile(route.Service, route.Model);
        }

        return new HyMt2RuntimeProfile(
            settings.Offline.HyMt2.ResolveModel(),
            OllamaRuntimeCatalog.ResolveBaseUrl(settings),
            Math.Clamp(settings.Offline.HyMt2.ContextTokens, 1_024, 8_192),
            Math.Max(0, settings.Offline.HyMt2.KeepAliveMinutes));
    }

    private static HyMt2RuntimeProfile CreateProfile(
        ApiServiceProfile service,
        ModelProfile model)
    {
        var maximumContext = HyMt2PromptBuilder.IsTencentHyMt2Model(model.ModelId)
            ? 8_192
            : 32_768;
        return new HyMt2RuntimeProfile(
            model.ModelId,
            service.BaseUrl.Trim(),
            Math.Clamp(model.ContextTokens, 1_024, maximumContext),
            Math.Max(0, model.KeepAliveMinutes));
    }
}
