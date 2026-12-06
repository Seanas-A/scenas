namespace DisplayScenes.Core.Layout;

/// <summary>Un écran dans le bureau Windows : coin haut-gauche et taille, en pixels réels entiers
/// (les mêmes coordonnées que celles envoyées à Windows). Toute la géométrie de disposition
/// travaille sur ce type ; le dessin à l'écran n'en est qu'une vue.</summary>
public readonly record struct ScreenRect(string Id, int X, int Y, int Width, int Height)
{
    public int Right => X + Width;
    public int Bottom => Y + Height;

    public ScreenRect Translate(Offset by) => this with { X = X + by.X, Y = Y + by.Y };
}

/// <summary>Un déplacement en pixels réels.</summary>
public readonly record struct Offset(int X, int Y)
{
    public static readonly Offset Zero = new(0, 0);
}
