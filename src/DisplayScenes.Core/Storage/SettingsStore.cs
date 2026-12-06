using System.Text.Json;
using DisplayScenes.Core.Models;

namespace DisplayScenes.Core.Storage;

public static class SettingsStore
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    public static AppSettings Load()
    {
        Paths.EnsureDataDir();
        if (!File.Exists(Paths.SettingsFile))
        {
            var defaults = new AppSettings();
            Save(defaults);
            return defaults;
        }

        var json = File.ReadAllText(Paths.SettingsFile);
        return JsonSerializer.Deserialize<AppSettings>(json, JsonOptions) ?? new AppSettings();
    }

    public static void Save(AppSettings settings)
    {
        Paths.EnsureDataDir();
        var json = JsonSerializer.Serialize(settings, JsonOptions);
        var temporaryFile = Paths.SettingsFile + ".tmp";
        File.WriteAllText(temporaryFile, json);
        File.Move(temporaryFile, Paths.SettingsFile, overwrite: true);
    }
}
