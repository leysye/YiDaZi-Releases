using System.Security.Cryptography;
using System.Text;

namespace YiDaZi.Services;

public static class TencentCloudSigner
{
    private const string Algorithm = "TC3-HMAC-SHA256";
    private const string ContentType = "application/json; charset=utf-8";
    private const string SignedHeaders = "content-type;host";

    public static string CreateAuthorization(
        string secretId,
        string secretKey,
        string host,
        string service,
        string payload,
        DateTimeOffset timestamp)
    {
        var unixTimestamp = timestamp.ToUnixTimeSeconds();
        var date = timestamp.UtcDateTime.ToString("yyyy-MM-dd");
        var canonicalHeaders = $"content-type:{ContentType}\nhost:{host}\n";
        var signedHeaders = SignedHeaders;
        var canonicalRequest =
            $"POST\n/\n\n{canonicalHeaders}\n{signedHeaders}\n{HashHex(payload)}";

        var credentialScope = $"{date}/{service}/tc3_request";
        var stringToSign =
            $"{Algorithm}\n{unixTimestamp}\n{credentialScope}\n{HashHex(canonicalRequest)}";

        var secretDate = HmacSha256(
            Encoding.UTF8.GetBytes("TC3" + secretKey),
            Encoding.UTF8.GetBytes(date));
        var secretService = HmacSha256(secretDate, Encoding.UTF8.GetBytes(service));
        var secretSigning = HmacSha256(secretService, Encoding.UTF8.GetBytes("tc3_request"));
        var signature = Convert.ToHexString(
                HmacSha256(secretSigning, Encoding.UTF8.GetBytes(stringToSign)))
            .ToLowerInvariant();

        return $"{Algorithm} Credential={secretId}/{credentialScope}, " +
               $"SignedHeaders={signedHeaders}, Signature={signature}";
    }

    private static string HashHex(string value)
    {
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value)))
            .ToLowerInvariant();
    }

    private static byte[] HmacSha256(byte[] key, byte[] data)
    {
        return HMACSHA256.HashData(key, data);
    }
}
