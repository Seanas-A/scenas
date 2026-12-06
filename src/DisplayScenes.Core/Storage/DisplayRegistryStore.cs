using System.Text.Json;
using DisplayScenes.Core.DisplayRegistry;

namespace DisplayScenes.Core.Storage;

public static class DisplayRegistryStore
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    public static List<DisplayRegistryEntry> Load()
    {
        Paths.EnsureDataDir();
        if (!File.Exists(Paths.DisplayRegistryFile))
            return new List<DisplayRegistryEntry>();

        var json = File.ReadAllText(Paths.DisplayRegistryFile);
        return JsonSerializer.Deserialize<List<DisplayRegistryEntry>>(json, JsonOptions) ?? new List<DisplayRegistryEntry>();
    }

    /// <summary>Écriture atomique : fichier temporaire puis remplacement.</summary>
    public static void Save(List<DisplayRegistryEntry> registry)
    {
        Paths.EnsureDataDir();
        var json = JsonSerializer.Serialize(registry, JsonOptions);
        var temporaryFile = Paths.DisplayRegistryFile + ".tmp";
        File.WriteAllText(temporaryFile, json);
        File.Move(temporaryFile, Paths.DisplayRegistryFile, overwrite: true);
    }
}
