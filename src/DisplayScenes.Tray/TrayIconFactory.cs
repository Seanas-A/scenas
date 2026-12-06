using System.Drawing.Drawing2D;

namespace DisplayScenes.Tray;

/// <summary>Icône de la zone de notification (même fichier AppIcon.ico que la fenêtre du
/// gestionnaire, une seule identité visuelle) et pastilles de couleur du menu.</summary>
internal static class TrayIconFactory
{
    public static Icon CreateAppIcon() =>
        new(Path.Combine(AppContext.BaseDirectory, "AppIcon.ico"));

    /// <summary>Petit disque de couleur utilisé comme image d'un item de menu (une scène = une couleur).</summary>
    public static Bitmap ColorSwatch(string colorHex, int size = 14)
    {
        var bmp = new Bitmap(size, size);
        using var g = Graphics.FromImage(bmp);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using var brush = new SolidBrush(ColorTranslator.FromHtml(colorHex));
        g.FillEllipse(brush, 1, 1, size - 2, size - 2);
        return bmp;
    }
}
