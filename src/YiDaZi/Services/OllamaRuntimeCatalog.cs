using YiDaZi.Models;

namespace YiDaZi.Services;

public static class OllamaRuntimeCatalog
{
    public static string ResolveBaseUrl(AppSettings settings)
    {
        foreach (var mode in new[]
                 {
                     TextProcessingMode.Translate,
                     TextProcessingMode.Chat,
                     TextProcessingMode.Explain,
                     TextProcessingMode.Meaning,
                     TextProcessingMode.Summarize,
                     TextProcessingMode.Answer,
                     TextProcessingMode.Polish,
                     TextProcessingMode.Rewrite,
                     TextProcessingMode.Expand
                 })
        {
            var route = UnifiedModelRouteResolver.Resolve(settings, mode);
            if (route?.Service.Kind == ApiServiceKinds.Ollama &&
                !string.IsNullOrWhiteSpace(route.Service.BaseUrl))
            {
                return route.Service.BaseUrl.Trim();
            }
        }

        var service = settings.ApiConfiguration.Services.FirstOrDefault(item =>
            item.IsEnabled &&
            item.Kind == ApiServiceKinds.Ollama &&
            !string.IsNullOrWhiteSpace(item.BaseUrl));
        return !string.IsNullOrWhiteSpace(service?.BaseUrl)
            ? service.BaseUrl.Trim()
            : settings.Offline.LocalAi.BaseUrl.Trim();
    }
}
