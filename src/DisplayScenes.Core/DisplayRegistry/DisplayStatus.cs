using DisplayScenes.Core.Display;

namespace DisplayScenes.Core.DisplayRegistry;

/// <summary>Projection d'un écran du registre pour l'UI : son entrée + son état live actuel, sans
/// exposer les types WindowsDisplayAPI hors de Core.</summary>
public sealed record DisplayStatus(
    DisplayRegistryEntry Entry,
    bool IsConnectedNow,
    bool IsActiveNow,
    bool IsPrimaryNow,
    int? CurrentResolutionWidth,
    int? CurrentResolutionHeight,
    double? CurrentRefreshRateHz,
    int CurrentPositionX,
    int CurrentPositionY)
{
    /// <summary>Ce que l'écran sait afficher, et ce qu'« automatique » y veut dire.</summary>
    public ModeCatalog Modes { get; } = ModeCatalog.From(Entry.KnownModes, Entry.PreferredMode);
}
