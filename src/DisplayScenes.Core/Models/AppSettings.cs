namespace DisplayScenes.Core.Models;

public sealed class AppSettings
{
    public bool StartWithWindows { get; set; } = true;
    public bool MinimizeToTray { get; set; } = true;
    public string Theme { get; set; } = "system"; // system | light | dark

    /// <summary>Sur les cartes des scènes, dessiner aussi en grisé les écrans que la scène éteint.</summary>
    public bool ShowOffScreens { get; set; }
    public bool ConfirmRiskyScenes { get; set; } = true;
    public int ConfirmDelaySeconds { get; set; } = 15;
    public bool HotkeysEnabled { get; set; } = true;
    public List<string> HideVirtualDisplayNamePatterns { get; set; } = new() { "Parsec*" };
    public bool StagedApply { get; set; }
}
