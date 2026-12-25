using YiDaZi.Models;

namespace YiDaZi.Services;

public static class EndpointPolicy
{
    public static string NormalizeResponsesEndpoint(string baseUrl)
    {
        return NormalizeAiEndpoint(baseUrl, AiApiFormats.Responses);
    }

    public static string NormalizeAiEndpoint(string baseUrl, string apiFormat)
    {
        if (string.IsNullOrWhiteSpace(baseUrl))
        {
            throw new TranslationServiceException("AI API 地址不能为空。");
        }

        if (!Uri.TryCreate(baseUrl.Trim(), UriKind.Absolute, out var uri))
        {
            throw new TranslationServiceException("AI API 地址格式无效。");
        }

        var secure = uri.Scheme == Uri.UriSchemeHttps ||
                     (uri.Scheme == Uri.UriSchemeHttp && uri.IsLoopback);
        if (!secure)
        {
            throw new TranslationServiceException(
                "AI API 必须使用 HTTPS；仅 localhost、127.0.0.1 或 [::1] 可使用 HTTP 进行本机测试。");
        }

        var normalized = uri.AbsoluteUri.TrimEnd('/');
        return apiFormat switch
        {
            AiApiFormats.ChatCompletions =>
                normalized.EndsWith("/chat/completions", StringComparison.OrdinalIgnoreCase)
                    ? normalized
                    : normalized + "/chat/completions",
            AiApiFormats.Responses =>
                normalized.EndsWith("/responses", StringComparison.OrdinalIgnoreCase)
                    ? normalized
                    : normalized + "/responses",
            _ => throw new TranslationServiceException("不支持的 AI 接口协议。")
        };
    }
}
