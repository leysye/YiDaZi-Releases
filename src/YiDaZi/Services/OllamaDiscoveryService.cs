using System.Diagnostics;
using System.Text.Json;
using YiDaZi.Models;

namespace YiDaZi.Services;

public sealed record OllamaModelInfo(string Name, long SizeBytes, DateTimeOffset? ModifiedAt);

public sealed record OllamaRunningModelInfo(
    string Name,
    long SizeBytes,
    long SizeVramBytes,
    int ContextLength);

public sealed class OllamaDiscoveryService
{
    private readonly HttpClient _httpClient;
    private readonly HttpClient _loadHttpClient;

    public OllamaDiscoveryService(HttpMessageHandler? handler = null)
    {
        _httpClient = handler is null
            ? new HttpClient()
            : new HttpClient(handler, disposeHandler: false);
        _httpClient.Timeout = TimeSpan.FromSeconds(5);
        _loadHttpClient = handler is null
            ? new HttpClient()
            : new HttpClient(handler, disposeHandler: false);
        _loadHttpClient.Timeout = TimeSpan.FromMinutes(3);
    }

    public async Task<IReadOnlyList<OllamaModelInfo>> GetModelsAsync(
        string baseUrl,
        CancellationToken cancellationToken)
    {
        var endpoint = BuildEndpoint(baseUrl, "api/tags");
        using var response = await _httpClient.GetAsync(endpoint, cancellationToken);
        var body = await response.Content.ReadAsStringAsync(cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            throw new TranslationServiceException(
                $"Ollama 返回 HTTP {(int)response.StatusCode}，请确认本地服务正常。");
        }

        using var document = JsonDocument.Parse(body);
        if (!document.RootElement.TryGetProperty("models", out var models) ||
            models.ValueKind != JsonValueKind.Array)
        {
            return [];
        }

        var result = new List<OllamaModelInfo>();
        foreach (var model in models.EnumerateArray())
        {
            var name = model.TryGetProperty("name", out var nameElement)
                ? nameElement.GetString()
                : null;
            if (string.IsNullOrWhiteSpace(name))
            {
                continue;
            }

            var size = model.TryGetProperty("size", out var sizeElement) &&
                       sizeElement.TryGetInt64(out var parsedSize)
                ? parsedSize
                : 0;
            DateTimeOffset? modified = null;
            if (model.TryGetProperty("modified_at", out var modifiedElement) &&
                DateTimeOffset.TryParse(modifiedElement.GetString(), out var parsedModified))
            {
                modified = parsedModified;
            }

            result.Add(new OllamaModelInfo(name, size, modified));
        }

        return result
            .OrderBy(model => model.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    public async Task<bool> StartServerIfInstalledAsync(
        CancellationToken cancellationToken)
    {
        if (await IsServerAvailableAsync(cancellationToken))
        {
            return true;
        }

        var executable = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Programs",
            "Ollama",
            "ollama.exe");
        if (!File.Exists(executable))
        {
            return false;
        }

        Process.Start(new ProcessStartInfo
        {
            FileName = executable,
            Arguments = "serve",
            UseShellExecute = false,
            CreateNoWindow = true,
            WindowStyle = ProcessWindowStyle.Hidden
        });

        for (var attempt = 0; attempt < 30; attempt++)
        {
            await Task.Delay(500, cancellationToken);
            if (await IsServerAvailableAsync(cancellationToken))
            {
                return true;
            }
        }

        return false;
    }

    public async Task<IReadOnlyList<OllamaRunningModelInfo>> GetRunningModelsAsync(
        string baseUrl,
        CancellationToken cancellationToken)
    {
        var endpoint = BuildEndpoint(baseUrl, "api/ps");
        using var response = await _httpClient.GetAsync(endpoint, cancellationToken);
        var body = await response.Content.ReadAsStringAsync(cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            throw new TranslationServiceException(
                $"Ollama 状态请求失败（HTTP {(int)response.StatusCode}）。");
        }

        using var document = JsonDocument.Parse(body);
        if (!document.RootElement.TryGetProperty("models", out var models) ||
            models.ValueKind != JsonValueKind.Array)
        {
            return [];
        }

        var result = new List<OllamaRunningModelInfo>();
        foreach (var model in models.EnumerateArray())
        {
            var name = model.TryGetProperty("name", out var nameElement)
                ? nameElement.GetString()
                : null;
            if (string.IsNullOrWhiteSpace(name))
            {
                continue;
            }

            var size = model.TryGetProperty("size", out var sizeElement) &&
                       sizeElement.TryGetInt64(out var parsedSize)
                ? parsedSize
                : 0;
            var sizeVram = model.TryGetProperty("size_vram", out var vramElement) &&
                           vramElement.TryGetInt64(out var parsedVram)
                ? parsedVram
                : 0;
            var contextLength = model.TryGetProperty("context_length", out var contextElement) &&
                                contextElement.TryGetInt32(out var parsedContext)
                ? parsedContext
                : 0;
            result.Add(new OllamaRunningModelInfo(
                name,
                size,
                sizeVram,
                contextLength));
        }

        return result;
    }

    public async Task PreloadModelAsync(
        string baseUrl,
        string model,
        int contextTokens,
        int keepAliveMinutes,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(model))
        {
            throw new TranslationServiceException("没有配置需要预加载的模型。");
        }

        var endpoint = BuildEndpoint(baseUrl, "api/generate");
        var payload = JsonSerializer.Serialize(new
        {
            model = model.Trim(),
            prompt = string.Empty,
            stream = false,
            keep_alive = $"{Math.Clamp(keepAliveMinutes, 1, 60)}m",
            options = new
            {
                num_ctx = Math.Clamp(contextTokens, 1_024, 32_768)
            }
        });
        using var request = new HttpRequestMessage(HttpMethod.Post, endpoint);
        request.Content = new StringContent(
            payload,
            System.Text.Encoding.UTF8,
            "application/json");
        using var response = await _loadHttpClient.SendAsync(
            request,
            cancellationToken);
        var body = await response.Content.ReadAsStringAsync(cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            throw new TranslationServiceException(
                $"预加载模型失败（HTTP {(int)response.StatusCode}）。{Truncate(body)}");
        }

        try
        {
            using var document = JsonDocument.Parse(body);
            if (document.RootElement.TryGetProperty("error", out var error))
            {
                throw new TranslationServiceException(
                    $"预加载模型失败：{error.GetString() ?? "Ollama 返回错误"}");
            }
        }
        catch (JsonException)
        {
            throw new TranslationServiceException("预加载模型的响应格式无效。");
        }
    }

    private async Task<bool> IsServerAvailableAsync(CancellationToken cancellationToken)
    {
        try
        {
            using var response = await _httpClient.GetAsync(
                "http://127.0.0.1:11434/api/version",
                cancellationToken);
            return response.IsSuccessStatusCode;
        }
        catch
        {
            return false;
        }
    }

    private static string BuildEndpoint(string baseUrl, string relativePath)
    {
        if (!Uri.TryCreate(baseUrl.Trim(), UriKind.Absolute, out var uri) ||
            !uri.IsLoopback ||
            (uri.Scheme != Uri.UriSchemeHttp &&
             uri.Scheme != Uri.UriSchemeHttps))
        {
            throw new TranslationServiceException(
                "Ollama 地址必须是本机回环 HTTP 地址，例如 http://127.0.0.1:11434。");
        }

        return uri.AbsoluteUri.TrimEnd('/') + "/" + relativePath.TrimStart('/');
    }

    private static string Truncate(string value)
    {
        return value.Length <= 240 ? value : value[..240];
    }
}
