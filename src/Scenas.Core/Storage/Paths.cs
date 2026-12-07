namespace Scenas.Core.Storage;

public static class Paths
{
    /// <summary>Les données de l'utilisateur : scènes, écrans connus, réglages. Hors du dossier
    /// d'installation, pour qu'elles survivent aux mises à jour et à une désinstallation.</summary>
    public static string DataDir { get; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Scenas");

    public static string ScenesFile => Path.Combine(DataDir, "scenes.json");
    public static string SettingsFile => Path.Combine(DataDir, "settings.json");
    public static string DisplayRegistryFile => Path.Combine(DataDir, "displays.json");

    public static void EnsureDataDir()
    {
        if (!Directory.Exists(DataDir))
            Directory.CreateDirectory(DataDir);
    }
}
