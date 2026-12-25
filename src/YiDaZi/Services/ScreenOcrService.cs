using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Text.RegularExpressions;
using Windows.Globalization;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;
using Windows.Storage.Streams;
using YiDaZi.Models;

namespace YiDaZi.Services;

public sealed partial class ScreenOcrService
{
    public async Task<string> RecognizeAsync(Bitmap screenshot)
    {
        var engine = CreateEngine();
        using var preparedBitmap = PrepareForOcr(screenshot, OcrEngine.MaxImageDimension);

        using var memoryStream = new MemoryStream();
        preparedBitmap.Save(memoryStream, ImageFormat.Png);
        var imageBytes = memoryStream.ToArray();

        var randomAccessStream = new InMemoryRandomAccessStream();
        var writer = new DataWriter(randomAccessStream.GetOutputStreamAt(0));
        writer.WriteBytes(imageBytes);
        await writer.StoreAsync();
        await writer.FlushAsync();
        writer.DetachStream();
        writer.Dispose();

        randomAccessStream.Seek(0);
        var decoder = await BitmapDecoder.CreateAsync(randomAccessStream);
        using var softwareBitmap = await decoder.GetSoftwareBitmapAsync(
            BitmapPixelFormat.Bgra8,
            BitmapAlphaMode.Premultiplied);

        var result = await engine.RecognizeAsync(softwareBitmap);
        var lines = result.Lines
            .Select(line => line.Text.Trim())
            .Where(line => !string.IsNullOrWhiteSpace(line));

        var text = NormalizeRecognizedText(string.Join(Environment.NewLine, lines));
        if (string.IsNullOrWhiteSpace(text))
        {
            throw new TranslationServiceException("截图中没有识别到清晰文字，请重新框选。");
        }

        return text;
    }

    public static string NormalizeRecognizedText(string text)
    {
        var normalized = CjkIntraCharacterSpacesRegex().Replace(text, string.Empty);
        return string.Join(
            Environment.NewLine,
            normalized
                .Replace("\r\n", "\n")
                .Replace('\r', '\n')
                .Split('\n')
                .Select(line => line.TrimEnd()));
    }

    private static OcrEngine CreateEngine()
    {
        var candidates = new[]
        {
            "zh-Hans",
            "zh-Hant",
            "en-US",
            "ja-JP",
            "ko-KR",
            "fr-FR",
            "de-DE",
            "es-ES",
            "ru-RU"
        };

        foreach (var languageCode in candidates)
        {
            var language = new Language(languageCode);
            if (!OcrEngine.IsLanguageSupported(language))
            {
                continue;
            }

            var engine = OcrEngine.TryCreateFromLanguage(language);
            if (engine is not null)
            {
                return engine;
            }
        }

        var profileEngine = OcrEngine.TryCreateFromUserProfileLanguages();
        if (profileEngine is not null)
        {
            return profileEngine;
        }

        var available = string.Join(
            "、",
            OcrEngine.AvailableRecognizerLanguages.Select(language => language.DisplayName));
        var availableText = string.IsNullOrWhiteSpace(available)
            ? "当前没有安装任何 OCR 语言包。"
            : $"当前可用：{available}。";

        throw new TranslationServiceException(
            "Windows OCR 语言包不可用。请在“设置 → 时间和语言 → 语言和区域”中安装中文或英语语言包后重试。" +
            availableText);
    }

    private static Bitmap PrepareForOcr(Bitmap source, uint maximumDimension)
    {
        var largestDimension = Math.Max(source.Width, source.Height);
        if (largestDimension <= maximumDimension)
        {
            return new Bitmap(source);
        }

        var scale = (double)maximumDimension / largestDimension;
        var width = Math.Max(1, (int)Math.Round(source.Width * scale));
        var height = Math.Max(1, (int)Math.Round(source.Height * scale));
        var resized = new Bitmap(width, height);

        using var graphics = Graphics.FromImage(resized);
        graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
        graphics.DrawImage(source, 0, 0, width, height);
        return resized;
    }

    [GeneratedRegex(
        @"(?<=[\p{IsCJKUnifiedIdeographs}\p{IsHiragana}\p{IsKatakana}\p{IsHangulSyllables}])[ \t]+(?=[\p{IsCJKUnifiedIdeographs}\p{IsHiragana}\p{IsKatakana}\p{IsHangulSyllables}])")]
    private static partial Regex CjkIntraCharacterSpacesRegex();
}

