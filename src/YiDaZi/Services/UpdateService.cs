using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text.Json;
using YiDaZi.Models;

namespace YiDaZi.Services;

public sealed record UpdateCheckResult(
    Version CurrentVersion,
    Version LatestVersion,
    bool UpdateAvailable,
    string DownloadUrl,
    string Sha256,
    string ReleaseNotes);

public sealed record UpdateDownloadResult(
    string FilePath,
    string Sha256);

public sealed class UpdateService
{
    private const long MaximumManifestBytes = 1024 * 1024;
    private const long MaximumUpdateBytes = 512L * 1024 * 1024;
    private const long DownloadHeadroomBytes = 128L * 1024 * 1024;

    private readonly HttpClient _httpClient;
    private readonly AppPaths _paths;

    public UpdateService(AppPaths paths, HttpMessageHandler? handler = null)
    {
        _paths = paths;
        _httpClient = handler is null
            ? new HttpClient(new HttpClientHandler
            {
                AllowAutoRedirect = false,
                AutomaticDecompression = DecompressionMethods.All
            })
            : new HttpClient(handler, disposeHandler: false);
        _httpClient.Timeout = TimeSpan.FromSeconds(20);
        _httpClient.DefaultRequestHeaders.UserAgent.ParseAdd("YiDaZi-Updater/0.12");
    }

    public async Task<UpdateCheckResult> CheckAsync(
        string manifestUrl,
        CancellationToken cancellationToken)
    {
        var manifestUri = ParseSecureUri(manifestUrl);
        using var response = await GetSecureResponseAsync(
            manifestUri,
            HttpCompletionOption.ResponseContentRead,
            cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            throw new TranslationServiceException(
                $"检查更新失败（HTTP {(int)response.StatusCode}）。");
        }
        var manifestBytes = await ReadLimitedBytesAsync(
            response.Content,
            MaximumManifestBytes,
            cancellationToken);
        var body = System.Text.Encoding.UTF8.GetString(manifestBytes);

        using var document = JsonDocument.Parse(body);
        var root = document.RootElement;
        var versionText = root.TryGetProperty("version", out var versionElement)
            ? versionElement.GetString()
            : null;
        if (!Version.TryParse(versionText, out var latestVersion))
        {
            throw new InvalidDataException("更新清单中的版本号无效。");
        }
        var downloadText = root.TryGetProperty("downloadUrl", out var downloadElement)
            ? downloadElement.GetString()
            : null;
        if (string.IsNullOrWhiteSpace(downloadText) ||
            !Uri.TryCreate(manifestUri, downloadText, out var downloadUri))
        {
            throw new InvalidDataException("更新清单中的下载地址无效。");
        }
        _ = ParseSecureUri(downloadUri.AbsoluteUri);
        var sha256 = root.TryGetProperty("sha256", out var shaElement)
            ? shaElement.GetString()?.Trim() ?? string.Empty
            : string.Empty;
        if (sha256.Length != 64 ||
            !sha256.All(Uri.IsHexDigit))
        {
            throw new InvalidDataException("更新清单未提供有效的 SHA256。");
        }
        var releaseNotes = root.TryGetProperty(
                "releaseNotes",
                out var notesElement)
            ? notesElement.GetString() ?? string.Empty
            : string.Empty;
        var currentVersion =
            typeof(UpdateService).Assembly.GetName().Version ?? new Version(0, 0);
        return new UpdateCheckResult(
            currentVersion,
            latestVersion,
            latestVersion > currentVersion,
            downloadUri.AbsoluteUri,
            sha256.ToLowerInvariant(),
            releaseNotes);
    }

    public async Task<UpdateDownloadResult> DownloadAsync(
        UpdateCheckResult update,
        IProgress<double>? progress,
        CancellationToken cancellationToken)
    {
        var directory = Path.Combine(_paths.RootDirectory, "updates");
        Directory.CreateDirectory(directory);
        var fileName =
            $"YiDaZi-win-x64-v{update.LatestVersion.ToString(3)}.zip";
        var destination = Path.Combine(directory, fileName);
        var temporary = destination + ".download";

        try
        {
            using var response = await GetSecureResponseAsync(
                new Uri(update.DownloadUrl, UriKind.Absolute),
                HttpCompletionOption.ResponseHeadersRead,
                cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                throw new TranslationServiceException(
                    $"下载更新失败（HTTP {(int)response.StatusCode}）。");
            }

            var total = response.Content.Headers.ContentLength;
            if (total > MaximumUpdateBytes)
            {
                throw new InvalidDataException(
                    "更新包超过 512 MB 安全上限，已拒绝下载。");
            }
            var drive = new DriveInfo(
                Path.GetPathRoot(directory)
                ?? throw new IOException("无法确定更新目录所在磁盘。"));
            var requiredBytes = (total ?? 0) + DownloadHeadroomBytes;
            if (drive.AvailableFreeSpace < requiredBytes)
            {
                throw new IOException(
                    "更新目录所在磁盘剩余空间不足，无法安全下载更新包。");
            }
            await using (var source = await response.Content.ReadAsStreamAsync(
                             cancellationToken))
            await using (var target = new FileStream(
                             temporary,
                             FileMode.Create,
                             FileAccess.Write,
                             FileShare.None,
                             81920,
                             useAsync: true))
            {
                var buffer = new byte[81920];
                long copied = 0;
                while (true)
                {
                    var read = await source.ReadAsync(buffer, cancellationToken);
                    if (read == 0)
                    {
                        break;
                    }
                    if (copied + read > MaximumUpdateBytes)
                    {
                        throw new InvalidDataException(
                            "更新包超过 512 MB 安全上限，已中止下载。");
                    }
                    await target.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
                    copied += read;
                    if (total is > 0)
                    {
                        progress?.Report(copied * 100d / total.Value);
                    }
                }
                await target.FlushAsync(cancellationToken);
            }

            string hash;
            await using (var hashStream = File.OpenRead(temporary))
            {
                hash = Convert.ToHexString(
                        await SHA256.HashDataAsync(hashStream, cancellationToken))
                    .ToLowerInvariant();
            }
            if (!string.Equals(hash, update.Sha256, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidDataException("更新包 SHA256 校验失败，已拒绝文件。");
            }

            File.Move(temporary, destination, overwrite: true);
            progress?.Report(100);
            return new UpdateDownloadResult(destination, hash);
        }
        finally
        {
            if (File.Exists(temporary))
            {
                File.Delete(temporary);
            }
        }
    }

    public static void OpenDownloadDirectory(UpdateDownloadResult result)
    {
        Process.Start(new ProcessStartInfo
        {
            FileName = "explorer.exe",
            Arguments = $"/select,\"{result.FilePath}\"",
            UseShellExecute = true
        });
    }

    private static Uri ParseSecureUri(string value)
    {
        if (!Uri.TryCreate(value?.Trim(), UriKind.Absolute, out var uri) ||
            (uri.Scheme != Uri.UriSchemeHttps &&
             !(uri.Scheme == Uri.UriSchemeHttp && uri.IsLoopback)))
        {
            throw new InvalidDataException(
                "更新地址必须使用 HTTPS；仅本机回环地址允许 HTTP。");
        }
        return uri;
    }

    private async Task<HttpResponseMessage> GetSecureResponseAsync(
        Uri initialUri,
        HttpCompletionOption completionOption,
        CancellationToken cancellationToken)
    {
        var current = ParseSecureUri(initialUri.AbsoluteUri);
        for (var redirect = 0; redirect <= 4; redirect++)
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, current);
            var response = await _httpClient.SendAsync(
                request,
                completionOption,
                cancellationToken);
            if ((int)response.StatusCode is < 300 or >= 400)
            {
                return response;
            }

            var location = response.Headers.Location;
            response.Dispose();
            if (location is null)
            {
                throw new TranslationServiceException(
                    "更新服务返回了缺少目标地址的重定向。");
            }

            current = ParseSecureUri(
                location.IsAbsoluteUri
                    ? location.AbsoluteUri
                    : new Uri(current, location).AbsoluteUri);
        }

        throw new TranslationServiceException(
            "更新服务重定向次数过多，已停止请求。");
    }

    private static async Task<byte[]> ReadLimitedBytesAsync(
        HttpContent content,
        long maximumBytes,
        CancellationToken cancellationToken)
    {
        if (content.Headers.ContentLength > maximumBytes)
        {
            throw new InvalidDataException("更新清单超过 1 MB 安全上限。");
        }

        await using var source = await content.ReadAsStreamAsync(cancellationToken);
        using var target = new MemoryStream();
        var buffer = new byte[16 * 1024];
        while (true)
        {
            var read = await source.ReadAsync(buffer, cancellationToken);
            if (read == 0)
            {
                break;
            }
            if (target.Length + read > maximumBytes)
            {
                throw new InvalidDataException("更新清单超过 1 MB 安全上限。");
            }
            target.Write(buffer, 0, read);
        }
        return target.ToArray();
    }
}
