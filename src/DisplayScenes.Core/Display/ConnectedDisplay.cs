using System.Drawing;

namespace DisplayScenes.Core.Display;

/// <summary>Un écran connu de Windows (allumé ou non), identifié par son nom EDID. Resolution et
/// RefreshRateHz ne sont renseignés que pour un écran actif.</summary>
public sealed record ConnectedDisplay(
    string Name, bool IsActive, bool IsPrimary, bool IsAvailable,
    Size? Resolution = null, double? RefreshRateHz = null);
