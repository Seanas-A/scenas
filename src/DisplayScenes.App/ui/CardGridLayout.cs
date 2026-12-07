namespace DisplayScenes.App;

/// <summary>La géométrie de la grille de cartes, sans rien d'affiché : combien de colonnes pour
/// une largeur donnée, où tombe chaque case, quelle case est sous un point. Les colonnes se
/// partagent toute la largeur : il ne reste jamais de vide à droite.</summary>
public static class CardGridLayout
{
    /// <summary>Le nombre de colonnes et la largeur de chacune.</summary>
    public readonly record struct Fit(int Columns, double ItemWidth);

    /// <summary>Autant de colonnes que la largeur en accepte sans descendre sous
    /// <paramref name="minItemWidth"/> (au moins une), élargies pour remplir toute la largeur.</summary>
    public static Fit FitColumns(double availableWidth, double minItemWidth, double gap)
    {
        if (double.IsInfinity(availableWidth) || double.IsNaN(availableWidth)) return new Fit(1, minItemWidth);

        var columns = Math.Max(1, (int)Math.Floor((availableWidth + gap) / (minItemWidth + gap)));
        return new Fit(columns, Math.Max(0, (availableWidth - gap * (columns - 1)) / columns));
    }

    /// <summary>Le coin haut-gauche de la case numéro <paramref name="index"/> (rangées de gauche
    /// à droite, puis de haut en bas).</summary>
    public static (double X, double Y) SlotOrigin(int index, Fit fit, double rowHeight, double gap) =>
        (index % fit.Columns * (fit.ItemWidth + gap), index / fit.Columns * (rowHeight + gap));

    /// <summary>La case la plus proche du point, parmi les <paramref name="slotCount"/> premières.</summary>
    public static int SlotAt(double x, double y, Fit fit, double rowHeight, double gap, int slotCount)
    {
        var column = Math.Clamp((int)Math.Floor((x + gap / 2) / (fit.ItemWidth + gap)), 0, fit.Columns - 1);
        var row = Math.Max(0, (int)Math.Floor((y + gap / 2) / (rowHeight + gap)));
        return Math.Clamp(row * fit.Columns + column, 0, Math.Max(0, slotCount - 1));
    }

    /// <summary>Déplace un élément : il se retrouve à la place <paramref name="to"/>, les autres
    /// gardent leur ordre.</summary>
    public static void Move<T>(IList<T> items, int from, int to)
    {
        var item = items[from];
        items.RemoveAt(from);
        items.Insert(to, item);
    }
}
