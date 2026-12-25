using YiDaZi.Models;
using YiDaZi.Services;

var mode = OfflineRoutingModes.OnlineFirst;
var clearLocalModel = false;
for (var index = 0; index < args.Length; index++)
{
    if (args[index] == "--mode" && index + 1 < args.Length)
    {
        mode = args[++index];
    }
    else if (args[index] == "--clear-local-model")
    {
        clearLocalModel = true;
    }
}

var paths = AppPaths.Create();
var store = new SettingsStore(paths);
var settings = store.Load();
settings.Offline.RoutingMode = mode;
if (clearLocalModel)
{
    settings.Offline.LocalAi.Model = string.Empty;
}

store.Save(settings);
Console.WriteLine($"Routing mode: {settings.Offline.RoutingMode}");
Console.WriteLine($"Local model: {(string.IsNullOrWhiteSpace(settings.Offline.LocalAi.Model) ? "<cleared>" : settings.Offline.LocalAi.Model)}");
