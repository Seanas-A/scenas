using System.Drawing;
using WindowsDisplayAPI.DisplayConfig;

namespace DisplayScenes.EngineTest;

/// <summary>Verdict de Windows sur une disposition fabriquée : acceptée telle quelle, et acceptée
/// si on l'autorise à ajuster ce qu'on lui envoie.</summary>
public sealed record ProbeVerdict(string Layout, bool AcceptedAsIs, bool AcceptedWithChanges);

/// <summary>Interroge Windows en validation seule : la demande porte le drapeau SDC_VALIDATE, donc
/// rien n'est appliqué et les écrans ne changent pas. Les dispositions essayées reprennent les
/// écrans allumés, à leur résolution actuelle, rangés côte à côte ; seule la position du dernier
/// varie d'un essai à l'autre.</summary>
public static class LayoutProbe
{
    public static IReadOnlyList<ProbeVerdict> Run()
    {
        var active = PathInfo.GetActivePaths().Where(p => p.TargetsInfo.Length > 0).ToList();
        if (active.Count < 2)
            return new[] { new ProbeVerdict("il faut au moins deux écrans allumés pour sonder", false, false) };

        // Le principal en premier, à l'origine ; les autres à sa droite, hauts alignés.
        var row = active.OrderByDescending(p => p.IsGDIPrimary).ToList();
        var positions = new List<Point>();
        var x = 0;
        foreach (var path in row)
        {
            positions.Add(new Point(x, 0));
            x += path.Resolution.Width;
        }

        var last = row.Count - 1;
        var before = row[last - 1];
        var beforeAt = positions[last - 1];
        var lastAt = positions[last];
        var lastSize = row[last].Resolution;

        List<Point> WithLastAt(Point at) => positions.Take(last).Append(at).ToList();

        var cornerY = beforeAt.Y + before.Resolution.Height;
        var layouts = new (string Name, List<PathInfo> Paths, List<Point> At)[]
        {
            ("disposition actuelle", active, active.Select(p => p.Position).ToList()),
            ("rangée, bords complets", row, positions),
            ("trou de 500 px avant le dernier écran", row, WithLastAt(new Point(lastAt.X + 500, 0))),
            ("recouvrement de 300 px sur l'écran précédent", row, WithLastAt(new Point(lastAt.X - 300, 0))),
            ("contact par le coin uniquement", row, WithLastAt(new Point(lastAt.X, cornerY))),
            ("bord commun de 1 px", row, WithLastAt(new Point(lastAt.X, cornerY - 1))),
            ("bord commun de 50 px", row, WithLastAt(new Point(lastAt.X, cornerY - 50))),
            ("bord commun de 100 px", row, WithLastAt(new Point(lastAt.X, cornerY - 100))),
            ("écran décalé au-dessus, bord commun de 100 px", row, WithLastAt(new Point(lastAt.X, -lastSize.Height + 100))),
            ("toute la rangée décalée : principal en (100, 100)", row, positions.Select(p => new Point(p.X + 100, p.Y + 100)).ToList()),
        };

        return layouts
            .Select(layout =>
            {
                var paths = layout.Paths
                    .Select((p, i) => new PathInfo(p.DisplaySource, layout.At[i], p.Resolution, p.PixelFormat, p.TargetsInfo))
                    .ToList();
                return new ProbeVerdict(
                    layout.Name,
                    AcceptedAsIs: PathInfo.ValidatePathInfos(paths, allowChanges: false),
                    AcceptedWithChanges: PathInfo.ValidatePathInfos(paths, allowChanges: true));
            })
            .ToList();
    }
}
