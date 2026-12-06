using System.Text.Json;
using System.Text.Json.Serialization;
using DisplayScenes.Core.Models;

namespace DisplayScenes.Core.Storage;

public static class SceneStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new JsonStringEnumConverter() },
    };

    /// <summary>Annonces de la dernière migration v1→v2 effectuée par Load() (écran déduit,
    /// position reprise de l'ancienne disposition...). Vide hors migration. À afficher une fois
    /// par l'appelant (toast), pas silencieux.</summary>
    public static List<string> LastMigrationNotices { get; private set; } = new();

    /// <summary>Charge les scènes depuis scenes.json. Fichier absent : aucune scène par défaut —
    /// l'app est générique, pas pré-remplie pour un matériel précis ; l'utilisateur crée sa
    /// première scène en capturant l'état actuel. Ancien format (v1, écrans par motif de nom) :
    /// migré une fois vers le nouveau schéma (registre + position libre) et réécrit.</summary>
    public static List<Scene> Load()
    {
        Paths.EnsureDataDir();
        LastMigrationNotices = new List<string>();
        if (!File.Exists(Paths.ScenesFile))
            return new List<Scene>();

        var json = File.ReadAllText(Paths.ScenesFile);

        if (SceneMigration.IsLegacyFormat(json))
        {
            File.Copy(Paths.ScenesFile, Paths.ScenesFile + ".v1.bak", overwrite: true);
            var (migratedScenes, registry, notices) = SceneMigration.Migrate(json, DisplayRegistryStore.Load());
            DisplayRegistryStore.Save(registry);
            Save(migratedScenes);
            LastMigrationNotices = notices;
            return migratedScenes;
        }

        var doc = JsonSerializer.Deserialize<SceneFile>(json, JsonOptions);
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
