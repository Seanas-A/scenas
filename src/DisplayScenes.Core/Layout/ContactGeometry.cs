namespace DisplayScenes.Core.Layout;

/// <summary>Mesure d'un déplacement, en proportion d'un écran de référence : un déplacement
/// horizontal compte en largeurs de cet écran, un déplacement vertical en hauteurs. Ainsi « sortir
/// par le plus court » veut dire « par le côté où l'écran mord le moins, en proportion », quelle
/// que soit sa résolution. Avec (1, 1) c'est la distance ordinaire en pixels.</summary>
public readonly record struct Metric(int ScaleX, int ScaleY)
{
    /// <summary>Compare deux déplacements : le plus court d'abord. À longueur égale, l'ordre est
    /// fixé une fois pour toutes (horizontal avant vertical, puis vers la droite, puis vers le
    /// bas) : le résultat ne dépend jamais de l'ordre dans lequel les écrans sont parcourus.</summary>
    public int Compare(Offset a, Offset b)
    {
        var byLength = Length(a).CompareTo(Length(b));
        if (byLength != 0) return byLength;

        var byVerticalPart = Math.Abs(a.Y).CompareTo(Math.Abs(b.Y));
        if (byVerticalPart != 0) return byVerticalPart;

        var byRight = b.X.CompareTo(a.X);
        return byRight != 0 ? byRight : b.Y.CompareTo(a.Y);
    }

    /// <summary>Carré de la longueur, mis au même dénominateur pour rester en entiers exacts :
    /// (x / ScaleX)² + (y / ScaleY)², multiplié par (ScaleX · ScaleY)².</summary>
    private Int128 Length(Offset offset) =>
        (Int128)offset.X * offset.X * ScaleY * ScaleY +
        (Int128)offset.Y * offset.Y * ScaleX * ScaleX;
}

/// <summary>La primitive de toute la disposition. Elle répond à une seule question : de combien
/// faut-il déplacer, au minimum, un groupe d'écrans pour qu'il soit collé à un autre sans rien
/// recouvrir ? La même réponse sert à écarter un écran lâché sur un autre et à ramener un écran
/// lâché à l'écart, y compris en diagonale (les deux axes sont alors corrigés ensemble).</summary>
public static class ContactGeometry
{
    /// <summary>Renvoie le plus petit déplacement de <paramref name="unit"/> (déplacé d'un seul
    /// tenant) après lequel aucun de ses écrans ne recouvre un écran de <paramref name="block"/>
    /// et au moins l'un d'eux partage avec le bloc un bord de longueur suffisante
    /// (<see cref="LayoutRules.RequiredContact"/>). Un tel déplacement existe toujours.</summary>
    /// <remarks>
    /// Raisonnement dans l'espace des déplacements (tx, ty). Pour une paire (u du groupe, b du
    /// bloc), les déplacements qui font se recouvrir u et b forment un rectangle ouvert. Les
    /// déplacements qui mettent u et b bord à bord sont sur le pourtour de ce rectangle ; ceux
    /// qui leur donnent assez de bord commun en sont les quatre côtés, raccourcis aux deux bouts.
    /// Les solutions sont donc ces côtés, privés de ce qui tombe à l'intérieur du rectangle d'une
    /// autre paire. Sur un côté, le point le plus proche de l'origine est soit sa projection,
    /// soit une extrémité d'un morceau restant : il suffit d'examiner ces quelques points.
    /// </remarks>
    public static Offset NearestContactTranslation(
        IReadOnlyList<ScreenRect> unit, IReadOnlyList<ScreenRect> block, Metric metric)
    {
        var zones = new List<OverlapZone>(unit.Count * block.Count);
        foreach (var u in unit)
            foreach (var b in block)
                zones.Add(new OverlapZone(
                    Left: b.X - u.Right, Right: b.Right - u.X,
                    Top: b.Y - u.Bottom, Bottom: b.Bottom - u.Y,
                    RequiredWidth: LayoutRules.RequiredContact(u.Width, b.Width),
                    RequiredHeight: LayoutRules.RequiredContact(u.Height, b.Height)));

        Offset? best = null;

        void Consider(Offset candidate)
        {
            foreach (var zone in zones)
                if (zone.StrictlyContains(candidate)) return;

            if (best is null || metric.Compare(candidate, best.Value) < 0) best = candidate;
        }

        // Un côté vertical : u collé à gauche ou à droite de b, tx imposé, ty libre entre deux bornes.
        void ConsiderColumn(int tx, int lowY, int highY)
        {
            Consider(new Offset(tx, Math.Clamp(0, lowY, highY)));
            Consider(new Offset(tx, lowY));
            Consider(new Offset(tx, highY));
            foreach (var other in zones)
            {
                if (other.Left >= tx || tx >= other.Right) continue;
                if (lowY <= other.Top && other.Top <= highY) Consider(new Offset(tx, other.Top));
                if (lowY <= other.Bottom && other.Bottom <= highY) Consider(new Offset(tx, other.Bottom));
            }
        }

        // Un côté horizontal : u collé au-dessus ou au-dessous de b, ty imposé, tx libre.
        void ConsiderRow(int ty, int lowX, int highX)
        {
            Consider(new Offset(Math.Clamp(0, lowX, highX), ty));
            Consider(new Offset(lowX, ty));
            Consider(new Offset(highX, ty));
            foreach (var other in zones)
            {
                if (other.Top >= ty || ty >= other.Bottom) continue;
                if (lowX <= other.Left && other.Left <= highX) Consider(new Offset(other.Left, ty));
                if (lowX <= other.Right && other.Right <= highX) Consider(new Offset(other.Right, ty));
            }
        }

        foreach (var zone in zones)
        {
            var lowY = zone.Top + zone.RequiredHeight;
            var highY = zone.Bottom - zone.RequiredHeight;
            ConsiderColumn(zone.Left, lowY, highY);
            ConsiderColumn(zone.Right, lowY, highY);

            var lowX = zone.Left + zone.RequiredWidth;
            var highX = zone.Right - zone.RequiredWidth;
            ConsiderRow(zone.Top, lowX, highX);
            ConsiderRow(zone.Bottom, lowX, highX);
        }

        return best ?? throw new InvalidOperationException(
            "Aucune position de contact trouvée : le groupe ou le bloc est vide.");
    }

    /// <summary>Pour une paire (u, b) : le rectangle ouvert des déplacements de u qui le font
    /// recouvrir b, et la longueur de bord commun exigée sur chaque axe.</summary>
    private readonly record struct OverlapZone(
        int Left, int Right, int Top, int Bottom, int RequiredWidth, int RequiredHeight)
    {
        public bool StrictlyContains(Offset offset) =>
            Left < offset.X && offset.X < Right && Top < offset.Y && offset.Y < Bottom;
    }
}
