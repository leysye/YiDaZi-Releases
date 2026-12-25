namespace YiDaZi.Models;

public sealed class OfflinePackManifest
{
    public int SchemaVersion { get; set; } = 1;

    public string Id { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;

    public string Type { get; set; } = string.Empty;

    public string Version { get; set; } = string.Empty;

    public string SourceLanguage { get; set; } = string.Empty;

    public string TargetLanguage { get; set; } = string.Empty;

    public string DatabaseFile { get; set; } = "dictionary.sqlite";

    public string Sha256 { get; set; } = string.Empty;

    public long SizeBytes { get; set; }

    public string License { get; set; } = string.Empty;

    public string Attribution { get; set; } = string.Empty;

    public string Homepage { get; set; } = string.Empty;
}

public sealed record OfflinePackInfo(
    OfflinePackManifest Manifest,
    string Directory)
{
    public string TypeDisplay => Manifest.Type switch
    {
        "dictionary" => "离线词典",
        "translation" => "离线翻译",
        "llm" => "离线 AI",
        _ => Manifest.Type
    };

    public string SizeDisplay => $"{Manifest.SizeBytes / 1024d / 1024d:F1} MB";
}
