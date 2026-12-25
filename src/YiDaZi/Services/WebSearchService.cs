using System.Net;
using System.Collections.Concurrent;
using System.Net.Http.Headers;
using System.Text.RegularExpressions;
using YiDaZi.Models;

namespace YiDaZi.Services;

public sealed record WebSearchResult(
    string Title,
    string Url,
    string Snippet,
    DateTimeOffset? PublishedAt = null);

public interface IWebSearchProvider
{
    string ProviderId { get; }

    Task<IReadOnlyList<WebSearchResult>> SearchAsync(
        string query,
        CancellationToken cancellationToken);
}

public sealed class WebSearchService : IWebSearchProvider
{
    private static readonly Regex AnchorPattern = new(
        "<a(?<attributes>[^>]*)>(?<content>[\\s\\S]*?)</a>",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex HrefPattern = new(
        "href=\"(?<url>[^\"]+)\"",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex SnippetPattern = new(
        "<a[^>]*class=\"result__snippet\"[^>]*>(?<snippet>[\\s\\S]*?)</a>",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private readonly HttpClient _httpClient;
    private readonly ConcurrentDictionary<string, CacheEntry> _cache =
        new(StringComparer.Ordinal);

    public WebSearchService(HttpMessageHandler? handler = null)
    {
        _httpClient = handler is null
            ? new HttpClient()
            : new HttpClient(handler, disposeHandler: false);
        _httpClient.Timeout = TimeSpan.FromSeconds(10);
        _httpClient.DefaultRequestHeaders.UserAgent.ParseAdd(
            "Mozilla/5.0 (Windows NT 10.0; Win64; x64) " +
            "AppleWebKit/537.36 (KHTML, like Gecko) " +
            "Chrome/124.0 Safari/537.36 YiDaZi/0.12");
        _httpClient.DefaultRequestHeaders.AcceptLanguage.ParseAdd(
            "zh-CN,zh;q=0.9,en;q=0.8");
        _httpClient.DefaultRequestHeaders.Accept.Add(
            new MediaTypeWithQualityHeaderValue("text/html"));
    }

    public string ProviderId => "duckduckgo-html";

    public async Task<IReadOnlyList<WebSearchResult>> SearchAsync(
        string query,
        CancellationToken cancellationToken)
    {
        var normalized = string.Join(
            ' ',
            query.Split(
                ['\r', '\n', '\t'],
                StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
        if (string.IsNullOrWhiteSpace(normalized))
        {
            return [];
        }
        if (normalized.Length > 500)
        {
            normalized = normalized[..500];
        }

        var cacheKey = normalized.ToLowerInvariant();
        if (_cache.TryGetValue(cacheKey, out var cached) &&
            cached.ExpiresAt > DateTimeOffset.UtcNow)
        {
            return cached.Results;
        }

        var endpoint =
            "https://html.duckduckgo.com/html/?q=" +
            Uri.EscapeDataString(normalized);
        using var response = await _httpClient.GetAsync(endpoint, cancellationToken);
        var body = await response.Content.ReadAsStringAsync(cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            throw new TranslationServiceException(
                $"联网查询失败（HTTP {(int)response.StatusCode}）。");
        }

        var results = ParseResults(body);
        if (results.Count == 0 &&
            (body.Contains("anomaly-modal", StringComparison.OrdinalIgnoreCase) ||
             body.Contains("challenge-form", StringComparison.OrdinalIgnoreCase)))
        {
            throw new TranslationServiceException(
                "联网查询被搜索服务拦截，请稍后重试或关闭联网开关。");
        }

        _cache[cacheKey] = new CacheEntry(
            DateTimeOffset.UtcNow.AddMinutes(10),
            results);
        return results;
    }

    private static List<WebSearchResult> ParseResults(string body)
    {
        var anchors = AnchorPattern.Matches(body)
            .Cast<Match>()
            .Where(match => match.Groups["attributes"].Value.Contains(
                "class=\"result__a\"",
                StringComparison.OrdinalIgnoreCase))
            .ToList();
        var results = new List<WebSearchResult>();
        for (var index = 0; index < anchors.Count && results.Count < 10; index++)
        {
            var anchor = anchors[index];
            var href = HrefPattern.Match(anchor.Groups["attributes"].Value);
            if (!href.Success)
            {
                continue;
            }

            var title = CleanHtml(anchor.Groups["content"].Value);
            var url = ResolveResultUrl(href.Groups["url"].Value);
            if (string.IsNullOrWhiteSpace(title) || string.IsNullOrWhiteSpace(url))
            {
                continue;
            }

            var blockEnd = index + 1 < anchors.Count
                ? anchors[index + 1].Index
                : Math.Min(body.Length, anchor.Index + 12_000);
            var block = body.Substring(
                anchor.Index + anchor.Length,
                Math.Max(0, blockEnd - anchor.Index - anchor.Length));
            var snippetMatch = SnippetPattern.Match(block);
            var snippet = snippetMatch.Success
                ? CleanHtml(snippetMatch.Groups["snippet"].Value)
                : string.Empty;
            results.Add(new WebSearchResult(title, url, snippet));
        }

        return results;
    }

    private static string CleanHtml(string value)
    {
        var withoutTags = Regex.Replace(value, "<[^>]+>", " ");
        var decoded = WebUtility.HtmlDecode(withoutTags);
        return Regex.Replace(decoded, @"\s+", " ").Trim();
    }

    private static string ResolveResultUrl(string value)
    {
        var decoded = WebUtility.HtmlDecode(value.Trim());
        if (decoded.StartsWith("//", StringComparison.Ordinal))
        {
            decoded = "https:" + decoded;
        }
        if (!Uri.TryCreate(decoded, UriKind.Absolute, out var uri))
        {
            return string.Empty;
        }

        if (uri.Host.Equals("duckduckgo.com", StringComparison.OrdinalIgnoreCase) ||
            uri.Host.EndsWith(".duckduckgo.com", StringComparison.OrdinalIgnoreCase))
        {
            var redirectQuery = uri.Query.TrimStart('?')
                .Split('&', StringSplitOptions.RemoveEmptyEntries)
                .Select(part => part.Split('=', 2))
                .FirstOrDefault(parts =>
                    parts.Length == 2 &&
                    string.Equals(parts[0], "uddg", StringComparison.Ordinal));
            if (redirectQuery is { Length: 2 } &&
                Uri.TryCreate(
                    Uri.UnescapeDataString(redirectQuery[1]),
                    UriKind.Absolute,
                    out var target))
            {
                uri = target;
            }
        }

        return uri.Scheme is "http" or "https" && !string.IsNullOrWhiteSpace(uri.Host)
            ? uri.AbsoluteUri
            : string.Empty;
    }

    private sealed record CacheEntry(
        DateTimeOffset ExpiresAt,
        IReadOnlyList<WebSearchResult> Results);
}
