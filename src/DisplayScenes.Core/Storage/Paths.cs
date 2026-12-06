namespace DisplayScenes.Core.Storage;

public static class Paths
{
    public static string DataDir { get; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DisplayScenes");

    public static string ScenesFile => Path.Combine(DataDir, "scenes.json");
    public static string SettingsFile => Path.Combine(DataDir, "settings.json");
    public static string DisplayRegistryFile => Path.Combine(DataDir, "displays.json");

    public static void EnsureDataDir()
    {
        if (!Directory.Exists(DataDir))
            Directory.CreateDirectory(DataDir);
    }
}
