using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.Data.Sqlite;
using YiDaZi.Models;

namespace YiDaZi.Services;

public sealed class OfflinePackManager
{
    private const long MaximumArchiveBytes = 2L * 1024 * 1024 * 1024;
    private const int MaximumEntries = 100;
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true
    };

    private readonly string _packsDirectory;

    public OfflinePackManager(AppPaths paths)
    {
        _packsDirectory = paths.OfflinePacksDirectory;
        Directory.CreateDirectory(_packsDirectory);
    }

    public string PacksDirectory => _packsDirectory;

    public IReadOnlyList<OfflinePackInfo> GetInstalledPacks()
    {
        var packs = new List<OfflinePackInfo>();
        foreach (var directory in Directory.EnumerateDirectories(_packsDirectory))
        {
            var manifestFile = Path.Combine(directory, "manifest.json");
            if (!File.Exists(manifestFile))
            {
                continue;
            }

            try
            {
                var manifest = ReadManifest(manifestFile);
                ValidateManifest(manifest, directory, verifyHash: false);
                packs.Add(new OfflinePackInfo(manifest, directory));
            }
            catch
            {
                // Invalid packs are ignored and can be deleted through file management.
            }
        }

        return packs
            .OrderBy(pack => pack.Manifest.Name, StringComparer.CurrentCulture)
            .ToList();
    }

    public OfflinePackInfo? GetDictionaryPack(string? preferredPackId)
    {
        var dictionaries = GetInstalledPacks()
            .Where(pack => string.Equals(
                pack.Manifest.Type,
                "dictionary",
                StringComparison.OrdinalIgnoreCase))
            .ToList();
        if (!string.IsNullOrWhiteSpace(preferredPackId))
        {
            var preferred = dictionaries.FirstOrDefault(pack =>
                string.Equals(
                    pack.Manifest.Id,
                    preferredPackId,
                    StringComparison.OrdinalIgnoreCase));
            if (preferred is not null)
            {
                return preferred;
            }
        }

        return dictionaries.FirstOrDefault();
    }

    public OfflinePackInfo InstallFromZip(string zipPath)
    {
        var archivePath = Path.GetFullPath(zipPath);
        if (!File.Exists(archivePath))
        {
            throw new FileNotFoundException("离线包文件不存在。", archivePath);
        }

        Directory.CreateDirectory(_packsDirectory);
        var stagingDirectory = Path.Combine(
            _packsDirectory,
            $".staging-{Guid.NewGuid():N}");
        string? destinationDirectory = null;
        Directory.CreateDirectory(stagingDirectory);

        try
        {
            ExtractArchive(archivePath, stagingDirectory);
            var manifestFile = Path.Combine(stagingDirectory, "manifest.json");
            if (!File.Exists(manifestFile))
            {
                throw new InvalidDataException("离线包缺少 manifest.json。");
            }

            var manifest = ReadManifest(manifestFile);
            ValidateManifest(manifest, stagingDirectory, verifyHash: true);
            destinationDirectory = Path.Combine(_packsDirectory, manifest.Id);
            if (Directory.Exists(destinationDirectory))
            {
                throw new IOException(
                    $"离线包 {manifest.Name} 已经安装。请先删除旧版本后再导入。");
            }

            Directory.CreateDirectory(destinationDirectory);
            foreach (var sourceFile in Directory.EnumerateFiles(
                         stagingDirectory,
                         "*",
                         SearchOption.AllDirectories))
            {
                var relativePath = Path.GetRelativePath(stagingDirectory, sourceFile);
                var destinationFile = Path.Combine(destinationDirectory, relativePath);
                Directory.CreateDirectory(
                    Path.GetDirectoryName(destinationFile) ?? destinationDirectory);
                File.Copy(sourceFile, destinationFile, overwrite: false);
            }

            Directory.Delete(stagingDirectory, recursive: true);
            stagingDirectory = string.Empty;
            var result = new OfflinePackInfo(manifest, destinationDirectory);
            destinationDirectory = null;
            return result;
        }
        finally
        {
            if (!string.IsNullOrWhiteSpace(stagingDirectory) &&
                Directory.Exists(stagingDirectory))
            {
                Directory.Delete(stagingDirectory, recursive: true);
            }

            if (!string.IsNullOrWhiteSpace(destinationDirectory) &&
                Directory.Exists(destinationDirectory))
            {
                Directory.Delete(destinationDirectory, recursive: true);
            }
        }
    }

    public void DeletePack(string packId)
    {
        var directory = GetPackDirectory(packId);
        if (Directory.Exists(directory))
        {
            SqliteConnection.ClearAllPools();
            Directory.Delete(directory, recursive: true);
        }
    }

    private static void ValidateManifest(
        OfflinePackManifest manifest,
        string packDirectory,
        bool verifyHash)
    {
        if (manifest.SchemaVersion != 1)
        {
            throw new InvalidDataException("不支持的离线包格式版本。");
        }

        if (string.IsNullOrWhiteSpace(manifest.Id) ||
            manifest.Id.Any(character =>
                !char.IsLetterOrDigit(character) &&
                character is not '.' and not '_' and not '-'))
        {
            throw new InvalidDataException("离线包 ID 无效。");
        }

        if (string.IsNullOrWhiteSpace(manifest.Name) ||
            string.IsNullOrWhiteSpace(manifest.Type) ||
            string.IsNullOrWhiteSpace(manifest.Version))
        {
            throw new InvalidDataException("离线包名称、类型和版本不能为空。");
        }

        var databasePath = Path.GetFullPath(
            Path.Combine(packDirectory, manifest.DatabaseFile));
        var normalizedRoot = Path.GetFullPath(packDirectory) + Path.DirectorySeparatorChar;
        if (!databasePath.StartsWith(normalizedRoot, StringComparison.OrdinalIgnoreCase) ||
            !File.Exists(databasePath))
        {
            throw new InvalidDataException("离线包数据库文件路径无效或不存在。");
        }

        var fileInfo = new FileInfo(databasePath);
        if (manifest.SizeBytes > 0 && fileInfo.Length != manifest.SizeBytes)
        {
            throw new InvalidDataException("离线包数据库大小与清单不一致。");
        }

        if (verifyHash)
        {
            var actualHash = ComputeSha256(databasePath);
            if (!string.Equals(actualHash, manifest.Sha256, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidDataException("离线包 SHA256 校验失败。");
            }
        }
    }

    private OfflinePackManifest ReadManifest(string manifestFile)
    {
        var fileInfo = new FileInfo(manifestFile);
        if (fileInfo.Length > 1024 * 1024)
        {
            throw new InvalidDataException("离线包清单文件过大。");
        }

        var json = File.ReadAllText(manifestFile);
        return JsonSerializer.Deserialize<OfflinePackManifest>(json, JsonOptions)
               ?? throw new InvalidDataException("无法解析离线包清单。");
    }

    private string GetPackDirectory(string packId)
    {
        if (string.IsNullOrWhiteSpace(packId) ||
            packId.Any(character =>
                !char.IsLetterOrDigit(character) &&
                character is not '.' and not '_' and not '-'))
        {
            throw new InvalidOperationException("离线包 ID 无效。");
        }

        var directory = Path.GetFullPath(Path.Combine(_packsDirectory, packId));
        var root = Path.GetFullPath(_packsDirectory) + Path.DirectorySeparatorChar;
        if (!directory.StartsWith(root, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("离线包目录越界。");
        }

        return directory;
    }

    private static void ExtractArchive(string archivePath, string stagingDirectory)
    {
        using var archive = ZipFile.OpenRead(archivePath);
        if (archive.Entries.Count > MaximumEntries)
        {
            throw new InvalidDataException("离线包文件数量过多。");
        }

        long totalBytes = 0;
        var root = Path.GetFullPath(stagingDirectory) + Path.DirectorySeparatorChar;
        foreach (var entry in archive.Entries)
        {
            totalBytes = checked(totalBytes + entry.Length);
            if (totalBytes > MaximumArchiveBytes)
            {
                throw new InvalidDataException("离线包解压后体积过大。");
            }

            var destination = Path.GetFullPath(
                Path.Combine(stagingDirectory, entry.FullName));
            if (!destination.StartsWith(root, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidDataException("离线包包含非法路径。");
            }

            if (string.IsNullOrEmpty(entry.Name))
            {
                Directory.CreateDirectory(destination);
                continue;
            }

            Directory.CreateDirectory(Path.GetDirectoryName(destination) ?? stagingDirectory);
            entry.ExtractToFile(destination, overwrite: true);
        }
    }

    private static string ComputeSha256(string filePath)
    {
        using var stream = File.OpenRead(filePath);
        return Convert.ToHexString(SHA256.HashData(stream)).ToLowerInvariant();
    }
}
