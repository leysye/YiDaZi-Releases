using System.Net;
using System.Net.Http.Headers;
using System.Net.Sockets;
using System.Text.RegularExpressions;
using YiDaZi.Models;

namespace YiDaZi.Services;

public sealed record WebPageContent(
    string Url,
    string Title,
    string Text,
    DateTimeOffset? PublishedAt);

public interface IWebPageContentFetcher
{
    Task<WebPageContent?> FetchAsync(
        string url,
        CancellationToken cancellationToken);
}

public sealed class WebPageContentService : IWebPageContentFetcher
{
    private const int MaximumResponseBytes = 2 * 1024 * 1024;
    private const int MaximumExtractedCharacters = 12_000;

    private readonly HttpClient _httpClient;
    private readonly bool _resolveDns;

    public WebPageContentService(
        HttpMessageHandler? handler = null,
        bool resolveDns = true)
    {
        _httpClient = handler is null
            ? new HttpClient(new HttpClientHandler
            {
                AllowAutoRedirect = false,
                AutomaticDecompression = DecompressionMethods.All
            })
            : new HttpClient(handler, disposeHandler: false);
        _httpClient.Timeout = TimeSpan.FromSeconds(8);
        _httpClient.DefaultRequestHeaders.UserAgent.ParseAdd(
            "Mozilla/5.0 (Windows NT 10.0; Win64; x64) " +
            "AppleWebKit/537.36 (KHTML, like Gecko) " +
            "Chrome/124.0 Safari/537.36 YiDaZi-WebReference/1.0");
        _httpClient.DefaultRequestHeaders.Accept.Add(
            new MediaTypeWithQualityHeaderValue("text/html"));
        _httpClient.DefaultRequestHeaders.AcceptLanguage.ParseAdd(
            "zh-CN,zh;q=0.9,en;q=0.8");
        _resolveDns = resolveDns;
    }

    public async Task<WebPageContent?> FetchAsync(
        string url,
        CancellationToken cancellationToken)
    {
        var current = await ResolveSafeUriAsync(url, cancellationToken);
        for (var redirect = 0; redirect <= 3; redirect++)
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, current);
            using var response = await _httpClient.SendAsync(
                request,
                HttpCompletionOption.ResponseHeadersRead,
                cancellationToken);
            if ((int)response.StatusCode is >= 300 and < 400)
            {
                if (response.Headers.Location is null)
                {
                    return null;
                }
                var next = response.Headers.Location.IsAbsoluteUri
                    ? response.Headers.Location
                    : new Uri(current, response.Headers.Location);
                current = await ResolveSafeUriAsync(
                    next.AbsoluteUri,
                    cancellationToken);
                continue;
            }
            if (!response.IsSuccessStatusCode)
            {
                return null;
            }

            var mediaType = response.Content.Headers.ContentType?.MediaType;
            if (string.IsNullOrWhiteSpace(mediaType) ||
                (!mediaType.Contains("html", StringComparison.OrdinalIgnoreCase) &&
                 !mediaType.Equals("text/plain", StringComparison.OrdinalIgnoreCase)))
            {
                return null;
            }

            await using var stream = await response.Content.ReadAsStreamAsync(
                cancellationToken);
            using var buffer = new MemoryStream();
            var chunk = new byte[32 * 1024];
            while (buffer.Length < MaximumResponseBytes)
            {
                var read = await stream.ReadAsync(chunk, cancellationToken);
                if (read == 0)
                {
                    break;
                }
                buffer.Write(
                    chunk,
                    0,
                    Math.Min(read, MaximumResponseBytes - (int)buffer.Length));
            }

            var encoding = ResolveEncoding(response.Content.Headers.ContentType?.CharSet);
            var html = encoding.GetString(buffer.ToArray());
            return Extract(current.AbsoluteUri, html);
        }

        return null;
    }

    public static async Task<bool> IsSafePublicUriAsync(
        Uri uri,
        bool resolveDns,
        CancellationToken cancellationToken)
    {
        if (!uri.IsAbsoluteUri ||
            (uri.Scheme != Uri.UriSchemeHttp &&
             uri.Scheme != Uri.UriSchemeHttps) ||
            !string.IsNullOrWhiteSpace(uri.UserInfo) ||
            string.IsNullOrWhiteSpace(uri.Host))
        {
            return false;
        }

        var host = uri.Host.Trim('[', ']');
        if (host.Equals("localhost", StringComparison.OrdinalIgnoreCase) ||
            host.EndsWith(".local", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        if (IPAddress.TryParse(host, out var literalAddress))
        {
            return IsPublicAddress(literalAddress);
        }
        if (!resolveDns)
        {
            return true;
        }

        try
        {
            var addresses = await Dns.GetHostAddressesAsync(host, cancellationToken);
            return addresses.Length > 0 && addresses.All(IsPublicAddress);
        }
        catch (Exception exception) when (
            exception is SocketException or OperationCanceledException)
        {
            return false;
        }
    }

    public static WebPageContent? Extract(string url, string html)
    {
        if (string.IsNullOrWhiteSpace(html))
        {
            return null;
        }

        var title = Regex.Match(
                html,
                @"<title[^>]*>(?<value>[\s\S]*?)</title>",
                RegexOptions.IgnoreCase)
            .Groups["value"].Value;
        if (string.IsNullOrWhiteSpace(title))
        {
            title = Regex.Match(
                    html,
                    @"<meta[^>]+property\s*=\s*[""']og:title[""'][^>]+content\s*=\s*[""'](?<value>[^""']+)",
                    RegexOptions.IgnoreCase)
                .Groups["value"].Value;
        }

        var publishedText = Regex.Match(
                html,
                @"<meta[^>]+(?:property|name)\s*=\s*[""'](?:article:published_time|date|pubdate)[""'][^>]+content\s*=\s*[""'](?<value>[^""']+)",
                RegexOptions.IgnoreCase)
            .Groups["value"].Value;
        DateTimeOffset? publishedAt =
            DateTimeOffset.TryParse(publishedText, out var parsedPublished)
                ? parsedPublished
                : null;

        var cleaned = Regex.Replace(
            html,
            @"<(script|style|noscript|svg|nav|header|footer|form)[^>]*>[\s\S]*?</\1>",
            " ",
            RegexOptions.IgnoreCase);
        cleaned = Regex.Replace(
            cleaned,
            @"</?(p|div|article|section|main|li|br|h[1-6]|tr|table)[^>]*>",
            "\n",
            RegexOptions.IgnoreCase);
        cleaned = Regex.Replace(cleaned, @"<[^>]+>", " ");
        cleaned = WebUtility.HtmlDecode(cleaned);
        cleaned = Regex.Replace(cleaned, @"[ \t\f\v]+", " ");
        cleaned = Regex.Replace(cleaned, @"\s*\n\s*", "\n");
        cleaned = Regex.Replace(cleaned, @"\n{3,}", "\n\n").Trim();
        if (cleaned.Length > MaximumExtractedCharacters)
        {
            cleaned = cleaned[..MaximumExtractedCharacters];
        }
        if (string.IsNullOrWhiteSpace(cleaned))
        {
            return null;
        }

        return new WebPageContent(
            url,
            NormalizeTitle(title, url),
            cleaned,
            publishedAt);
    }

    private async Task<Uri> ResolveSafeUriAsync(
        string value,
        CancellationToken cancellationToken)
    {
        if (!Uri.TryCreate(value?.Trim(), UriKind.Absolute, out var uri) ||
            !await IsSafePublicUriAsync(uri, _resolveDns, cancellationToken))
        {
            throw new TranslationServiceException(
                "网页参考拒绝了不安全的网址。");
        }
        return uri;
    }

    private static bool IsPublicAddress(IPAddress address)
    {
        if (address.IsIPv4MappedToIPv6)
        {
            address = address.MapToIPv4();
        }
        if (IPAddress.IsLoopback(address))
        {
            return false;
        }

        var bytes = address.GetAddressBytes();
        if (address.AddressFamily == AddressFamily.InterNetwork)
        {
            return bytes[0] is not 0 and not 10 and not 127 &&
                   !(bytes[0] == 100 && bytes[1] is >= 64 and <= 127) &&
                   !(bytes[0] == 169 && bytes[1] == 254) &&
                   !(bytes[0] == 172 && bytes[1] is >= 16 and <= 31) &&
                   !(bytes[0] == 192 && bytes[1] == 168) &&
                   !(bytes[0] == 192 && bytes[1] == 0 && bytes[2] is 0 or 2) &&
                   !(bytes[0] >= 224);
        }
        if (address.AddressFamily == AddressFamily.InterNetworkV6)
        {
            return !address.Equals(IPAddress.IPv6Any) &&
                   !address.IsIPv6LinkLocal &&
                   !address.IsIPv6Multicast &&
                   (bytes[0] & 0xFE) != 0xFC;
        }

        return false;
    }

    private static System.Text.Encoding ResolveEncoding(string? charset)
    {
        try
        {
            return !string.IsNullOrWhiteSpace(charset)
                ? System.Text.Encoding.GetEncoding(charset.Trim('"', ' '))
                : System.Text.Encoding.UTF8;
        }
        catch (ArgumentException)
        {
            return System.Text.Encoding.UTF8;
        }
    }

    private static string NormalizeTitle(string title, string url)
    {
        var value = WebUtility.HtmlDecode(
                Regex.Replace(title, @"\s+", " ").Trim());
        if (!string.IsNullOrWhiteSpace(value))
        {
            return value;
        }
        return Uri.TryCreate(url, UriKind.Absolute, out var uri)
            ? uri.Host
            : url;
    }
}
