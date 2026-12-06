using DisplayScenes.Core.DisplayRegistry;
using DisplayScenes.Core.Models;

namespace DisplayScenes.Core.Layout;

/// <summary>Le pont entre une scène et la géométrie : quels rectangles composent sa disposition,
/// et comment y réécrire des positions. La disposition d'une scène ne contient que ses écrans
/// allumés ; un écran éteint n'a pas de place dans le bureau Windows.</summary>
public static class SceneLayout
{
    /// <summary>Taille d'un écran telle que la scène la demande : la résolution choisie dans la
    /// scène, sinon celle que l'écran a en ce moment, sinon la dernière connue.</summary>
    public static (int Width, int Height) SizeOf(DisplayPlacement placement, DisplayStatus? status) => (
        placement.ResolutionWidth ?? status?.CurrentResolutionWidth ?? status?.Entry.LastKnownResolutionWidth ?? 1920,
        placement.ResolutionHeight ?? status?.CurrentResolutionHeight ?? status?.Entry.LastKnownResolutionHeight ?? 1080);

    /// <summary>Les écrans allumés de la scène, en pixels réels, dans l'ordre de la scène.</summary>
    public static IReadOnlyList<ScreenRect> ActiveRects(
        IEnumerable<DisplayPlacement> placements, Func<string, DisplayStatus?> statusFor) =>
        placements.Where(p => p.On).Select(p =>
        {
            var (width, height) = SizeOf(p, statusFor(p.DisplayRegistryEntryId));
            return new ScreenRect(p.DisplayRegistryEntryId, p.PositionX, p.PositionY, width, height);
        }).ToArray();

    /// <summary>Écrit dans la scène les positions d'une disposition, ramenée à l'écran principal
    /// en (0, 0) comme Windows l'exige.</summary>
    public static void Write(IReadOnlyList<DisplayPlacement> placements, IReadOnlyList<ScreenRect> layout)
    {
        if (layout.Count == 0) return;

        var primary = placements.FirstOrDefault(p => p.On && p.Primary) ?? placements.First(p => p.On);
        foreach (var screen in LayoutSolver.Normalize(layout, primary.DisplayRegistryEntryId))
        {
            var placement = placements.First(p => p.DisplayRegistryEntryId == screen.Id);
            placement.PositionX = screen.X;
            placement.PositionY = screen.Y;
        }
    }

    /// <summary>Remet la scène d'aplomb après un changement qui n'est pas un glisser (écran allumé
    /// ou éteint, résolution ou écran principal modifié) : l'écran principal ne bouge pas, les
    /// autres se recollent autour de lui.</summary>
    public static void Settle(IReadOnlyList<DisplayPlacement> placements, Func<string, DisplayStatus?> statusFor)
    {
        var layout = ActiveRects(placements, statusFor);
        if (layout.Count == 0) return;

        var primary = placements.FirstOrDefault(p => p.On && p.Primary) ?? placements.First(p => p.On);
        Write(placements, LayoutSolver.Settle(layout, primary.DisplayRegistryEntryId));
    }
}
