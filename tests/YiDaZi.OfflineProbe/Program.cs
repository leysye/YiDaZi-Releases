using System.Diagnostics;
using YiDaZi.Services;

if (args.Length < 1)
{
    Console.Error.WriteLine("Usage: YiDaZi.OfflineProbe <offline-pack.zip>");
    return 2;
}

if (string.Equals(args[0], "--existing", StringComparison.OrdinalIgnoreCase))
{
    var existingPaths = AppPaths.Create();
    Console.WriteLine($"Data directory: {existingPaths.RootDirectory}");
    Console.WriteLine($"Data root source: {existingPaths.DataRootSource}");
    var existingSettings = new SettingsStore(existingPaths).Load();
    var existingManager = new OfflinePackManager(existingPaths);
    var existingDictionary = new LocalDictionaryService(
        existingManager,
        () => existingSettings.Offline.DictionaryPackId);
    foreach (var word in new[] { "hello", "went", "children", "translation" })
    {
        var watch = Stopwatch.StartNew();
        var found = existingDictionary.TryLookup(word, out var entry);
        watch.Stop();
        if (!found || entry is null)
        {
            Console.Error.WriteLine($"FAIL existing lookup {word}");
            return 1;
        }

        Console.WriteLine(
            $"PASS existing lookup {word} -> {entry.Word} " +
            $"latency={watch.ElapsedMilliseconds}ms");
    }

    return 0;
}

var keepInstalledPack = args.Any(argument =>
    string.Equals(argument, "--keep", StringComparison.OrdinalIgnoreCase));
var packPath = Path.GetFullPath(args[0]);
var paths = AppPaths.Create();
var settingsStore = new SettingsStore(paths);
var manager = new OfflinePackManager(paths);

try
{
    var installWatch = Stopwatch.StartNew();
    var installed = manager.InstallFromZip(packPath);
    installWatch.Stop();
    Console.WriteLine(
        $"PASS install {installed.Manifest.Name} {installed.Manifest.Version} " +
        $"latency={installWatch.ElapsedMilliseconds}ms size={installed.Manifest.SizeBytes} ");
    var settings = settingsStore.Load();
    settings.Offline.DictionaryPackId = installed.Manifest.Id;
    settingsStore.Save(settings);

    var dictionary = new LocalDictionaryService(
        manager,
        () => installed.Manifest.Id);
    var warmupWatch = Stopwatch.StartNew();
    dictionary.Warmup();
    warmupWatch.Stop();
    Console.WriteLine($"PASS warmup latency={warmupWatch.ElapsedMilliseconds}ms");
    foreach (var word in new[] { "hello", "went", "children", "translation" })
    {
        var watch = Stopwatch.StartNew();
        var found = dictionary.TryLookup(word, out var entry);
        watch.Stop();
        if (!found || entry is null)
        {
            Console.Error.WriteLine($"FAIL lookup {word}");
            return 1;
        }

        Console.WriteLine(
            $"PASS lookup {word} -> {entry.Word} latency={watch.ElapsedMilliseconds}ms " +
            $"{entry.DisplayText.ReplaceLineEndings(" | ")}");
    }

    if (keepInstalledPack)
    {
        Console.WriteLine("PASS keep installed offline dictionary");
    }
    else
    {
        manager.DeletePack(installed.Manifest.Id);
        Console.WriteLine("PASS delete");
    }

    return 0;
}
finally
{
    if (!keepInstalledPack && Directory.Exists(paths.RootDirectory))
    {
        Directory.Delete(paths.RootDirectory, recursive: true);
    }
}
