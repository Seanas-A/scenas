using Scenas.Core.Audio;
using Scenas.Core.DisplayRegistry;
using Scenas.Core.Models;

namespace Scenas.Core;

/// <summary>Relève l'état réel pour en faire une scène : c'est ce que fait « capturer l'état
/// actuel », une nouvelle scène, et la toute première scène créée au premier lancement.</summary>
public static class SceneCapture
{
    /// <summary>Une scène qui reproduit l'état actuel : l'appliquer tout de suite ne changerait
    /// rien.</summary>
    public static Scene Scene(string name, IEnumerable<DisplayStatus> statuses, AudioState audio) => new()
    {
        Name = name,
        Displays = Placements(statuses),
        AudioNamePattern = audio.Default?.Name ?? "",
    };

    /// <summary>Les écrans tels qu'ils sont : allumés ou non, leur place, le principal. Le mode
    /// réel n'est noté que s'il n'est pas celui qu'« automatique » donnerait. Un écran éteint
    /// garde la place qu'il avait dans <paramref name="previous"/>, s'il y était.</summary>
    public static List<DisplayPlacement> Placements(
        IEnumerable<DisplayStatus> statuses, IReadOnlyList<DisplayPlacement>? previous = null)
    {
        var placements = statuses.Select(status =>
        {
            var before = previous?.FirstOrDefault(p => p.DisplayRegistryEntryId == status.Entry.Id);
            var explicitMode = status.CurrentMode is { } current && current != status.Modes.Resolve(null, null, null) ? current : null;
            return new DisplayPlacement
            {
                DisplayRegistryEntryId = status.Entry.Id,
                On = status.IsActiveNow,
                Primary = status.IsActiveNow && status.IsPrimaryNow,
                PositionX = status.IsActiveNow ? status.CurrentPositionX : before?.PositionX ?? status.CurrentPositionX,
                PositionY = status.IsActiveNow ? status.CurrentPositionY : before?.PositionY ?? status.CurrentPositionY,
                ResolutionWidth = explicitMode?.Width,
                ResolutionHeight = explicitMode?.Height,
                RefreshRateHz = explicitMode?.RefreshRateHz,
            };
        }).ToList();

        if (!placements.Any(p => p.Primary) && placements.FirstOrDefault(p => p.On) is { } first)
            first.Primary = true;
        return placements;
    }
}
