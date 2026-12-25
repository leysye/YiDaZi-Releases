using System.Media;
using Windows.Media.SpeechSynthesis;
using Windows.Storage.Streams;
using YiDaZi.Models;

namespace YiDaZi.Services;

public sealed class TextToSpeechService : IDisposable
{
    private SoundPlayer? _currentPlayer;
    private MemoryStream? _currentAudio;

    public async Task SpeakAsync(string text, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return;
        }

        if (text.Length > 3_000)
        {
            throw new TranslationServiceException("朗读内容最多 3,000 个字符。");
        }

        using var synthesizer = new SpeechSynthesizer();
        var expectedLanguage = LanguageCatalog.ContainsCjk(text) ? "zh" : "en";
        var voice = SpeechSynthesizer.AllVoices.FirstOrDefault(item =>
            item.Language.StartsWith(expectedLanguage, StringComparison.OrdinalIgnoreCase));
        if (voice is not null)
        {
            synthesizer.Voice = voice;
        }

        using var speechStream = await synthesizer.SynthesizeTextToStreamAsync(text);
        cancellationToken.ThrowIfCancellationRequested();

        var size = checked((int)speechStream.Size);
        var bytes = new byte[size];
        using var inputStream = speechStream.GetInputStreamAt(0);
        using var reader = new DataReader(inputStream);
        await reader.LoadAsync((uint)size);
        reader.ReadBytes(bytes);

        var audio = new MemoryStream(bytes, writable: false);
        var player = new SoundPlayer(audio);
        player.Load();

        _currentPlayer?.Stop();
        _currentPlayer?.Dispose();
        _currentAudio?.Dispose();

        _currentPlayer = player;
        _currentAudio = audio;
        player.Play();
    }

    public void Stop()
    {
        _currentPlayer?.Stop();
    }

    public void Dispose()
    {
        _currentPlayer?.Dispose();
        _currentAudio?.Dispose();
    }
}

