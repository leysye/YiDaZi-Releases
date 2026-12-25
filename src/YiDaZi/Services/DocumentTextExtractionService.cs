using System.IO.Compression;
using System.Text;
using System.Xml.Linq;

namespace YiDaZi.Services;

public sealed record DocumentTextResult(
    string Text,
    string FileName,
    int CharacterCount);

public static class DocumentTextExtractionService
{
    public const int MaximumCharacters = 200_000;

    static DocumentTextExtractionService()
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
    }

    private static readonly HashSet<string> TextExtensions =
        new(StringComparer.OrdinalIgnoreCase)
        {
            ".txt", ".md", ".markdown", ".json", ".csv", ".log", ".xml",
            ".yaml", ".yml", ".html", ".htm", ".srt", ".vtt",
            ".cs", ".py", ".js", ".ts", ".css", ".sql"
        };

    public static DocumentTextResult Read(string filePath)
    {
        var fullPath = Path.GetFullPath(filePath);
        if (!File.Exists(fullPath))
        {
            throw new FileNotFoundException("选择文件不存在。", fullPath);
        }

        var info = new FileInfo(fullPath);
        if (info.Length > 25 * 1024 * 1024)
        {
            throw new InvalidDataException("文件超过 25 MB，请先拆分后再翻译。");
        }

        var extension = Path.GetExtension(fullPath);
        string text;
        if (string.Equals(extension, ".docx", StringComparison.OrdinalIgnoreCase))
        {
            text = ReadDocx(fullPath);
        }
        else if (TextExtensions.Contains(extension))
        {
            text = DecodeText(File.ReadAllBytes(fullPath));
        }
        else
        {
            throw new InvalidDataException(
                "暂不支持该文件格式。当前支持 TXT、Markdown、JSON、CSV、" +
                "日志、HTML、字幕、DOCX 和常见代码文本。");
        }

        text = text.Replace("\0", string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(text))
        {
            throw new InvalidDataException("文件中没有可翻译文字。");
        }
        if (text.Length > MaximumCharacters)
        {
            throw new InvalidDataException(
                $"文件包含 {text.Length:N0} 字符，超过 {MaximumCharacters:N0} 字符上限。请拆分后再翻译。");
        }

        return new DocumentTextResult(text, info.Name, text.Length);
    }

    private static string DecodeText(byte[] bytes)
    {
        if (bytes.AsSpan().StartsWith(Encoding.UTF8.Preamble))
        {
            return Encoding.UTF8.GetString(bytes.AsSpan(Encoding.UTF8.Preamble.Length));
        }
        if (bytes.AsSpan().StartsWith(Encoding.Unicode.Preamble))
        {
            return Encoding.Unicode.GetString(bytes.AsSpan(Encoding.Unicode.Preamble.Length));
        }
        if (bytes.AsSpan().StartsWith(Encoding.BigEndianUnicode.Preamble))
        {
            return Encoding.BigEndianUnicode.GetString(
                bytes.AsSpan(Encoding.BigEndianUnicode.Preamble.Length));
        }
        if (bytes.AsSpan().StartsWith(Encoding.UTF32.Preamble))
        {
            return Encoding.UTF32.GetString(bytes.AsSpan(Encoding.UTF32.Preamble.Length));
        }

        try
        {
            return new UTF8Encoding(
                encoderShouldEmitUTF8Identifier: false,
                throwOnInvalidBytes: true).GetString(bytes);
        }
        catch (DecoderFallbackException)
        {
            try
            {
                return Encoding.GetEncoding(
                        54_936,
                        EncoderFallback.ExceptionFallback,
                        DecoderFallback.ExceptionFallback)
                    .GetString(bytes);
            }
            catch (DecoderFallbackException exception)
            {
                throw new InvalidDataException(
                    "文件编码无法识别。请另存为 UTF-8 或 GB18030 后重试。",
                    exception);
            }
        }
    }

    private static string ReadDocx(string filePath)
    {
        using var archive = ZipFile.OpenRead(filePath);
        var documentEntry = archive.GetEntry("word/document.xml")
                            ?? throw new InvalidDataException("DOCX 中缺少正文内容。");
        if (documentEntry.Length > 25 * 1024 * 1024)
        {
            throw new InvalidDataException("DOCX 正文解压后过大，请先拆分文件。");
        }

        using var stream = documentEntry.Open();
        var document = XDocument.Load(stream, LoadOptions.PreserveWhitespace);
        var builder = new StringBuilder();
        foreach (var paragraph in document
                     .Descendants()
                     .Where(element => element.Name.LocalName == "p"))
        {
            var paragraphText = string.Concat(
                paragraph.Descendants()
                    .Where(element => element.Name.LocalName == "t")
                    .Select(element => element.Value));
            if (!string.IsNullOrWhiteSpace(paragraphText))
            {
                builder.AppendLine(paragraphText);
            }
        }

        return builder.ToString();
    }
}
