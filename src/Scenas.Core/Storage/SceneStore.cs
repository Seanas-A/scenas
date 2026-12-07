using System.Text.Json;
using System.Text.Json.Serialization;
using Scenas.Core.Models;

namespace Scenas.Core.Storage;

public static class SceneStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new JsonStringEnumConverter() },
    };

    /// <summary>Faux tant qu'aucune scène n'a jamais été enregistrée : c'est le premier lancement.</summary>
    public static bool HasFile => File.Exists(Paths.ScenesFile);

    /// <summary>Charge les scènes depuis scenes.json ; aucune si le fichier n'existe pas encore.</summary>
    public static List<Scene> Load()
    {
        Paths.EnsureDataDir();
        if (!HasFile) return new List<Scene>();

        var doc = JsonSerializer.Deserialize<SceneFile>(File.ReadAllText(Paths.ScenesFile), JsonOptions);
        return doc?.Scenes ?? new List<Scene>();
    }

    /// <summary>Écriture atomique : fichier temporaire puis remplacement, pour ne jamais laisser
    /// scenes.json à moitié écrit si le process est interrompu en cours de sauvegarde.</summary>
    public static void Save(List<Scene> scenes)
    {
        Paths.EnsureDataDir();
        var json = JsonSerializer.Serialize(new SceneFile { Scenes = scenes }, JsonOptions);
        var temporaryFile = Paths.ScenesFile + ".tmp";
        File.WriteAllText(temporaryFile, json);
        File.Move(temporaryFile, Paths.ScenesFile, overwrite: true);
    }

    private sealed class SceneFile
    {
        public int Version { get; set; } = 2;
        public List<Scene> Scenes { get; set; } = new();
    }
}
