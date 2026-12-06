namespace DisplayScenes.Core.Layout;

/// <summary>Accroche légère pendant le glisser : quand un bord ou le milieu de l'écran tenu passe
/// à portée d'un bord ou du milieu d'un autre écran, il s'y aligne. Les deux axes sont
/// indépendants, et rien à portée veut dire aucun déplacement. Ce n'est qu'une aide au geste : la
/// validité de la disposition est l'affaire de <see cref="LayoutSolver"/>, pas la sienne.</summary>
public static class AlignmentGuides
{
    /// <summary>Renvoie <paramref name="held"/> décalé, sur chaque axe, vers le repère le plus
    /// proche parmi ceux situés à moins de <paramref name="reach"/> pixels réels.</summary>
    public static ScreenRect Snap(ScreenRect held, IReadOnlyList<ScreenRect> others, int reach) => held with
    {
        X = held.X + NearestGuide(held.X, held.Width, others.Select(o => (o.X, o.Width)), reach),
        Y = held.Y + NearestGuide(held.Y, held.Height, others.Select(o => (o.Y, o.Height)), reach),
    };

    /// <summary>Sur un axe : le plus petit décalage qui amène un repère de l'écran tenu (début,
    /// fin, milieu) sur un repère d'un autre écran, ou 0 si aucun n'est à portée.</summary>
    private static int NearestGuide(int start, int length, IEnumerable<(int Start, int Length)> others, int reach)
    {
        var end = start + length;
        var best = 0;
        var bestDistance = reach;

        void Consider(int shift)
        {
            var distance = Math.Abs(shift);
            if (distance < bestDistance) { bestDistance = distance; best = shift; }
        }

        foreach (var other in others)
        {
            var otherEnd = other.Start + other.Length;
            Consider(other.Start - end);       // bord à bord : ma fin contre son début
            Consider(otherEnd - start);        // bord à bord : mon début contre sa fin
            Consider(other.Start - start);     // débuts alignés (deux hauts, deux bords gauches)
            Consider(otherEnd - end);          // fins alignées (deux bas, deux bords droits)
            Consider((other.Start + otherEnd - start - end) / 2); // milieux alignés
        }

        return best;
    }
}
