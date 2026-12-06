using DisplayScenes.Core;
using DisplayScenes.Core.Models;

namespace DisplayScenes.Tray;

/// <summary>Construit le menu Windows natif du clic droit : pastille de couleur par scène, coche
/// sur l'active (détectée en relisant l'état réel, jamais mémorisée), raccourci en regard.</summary>
internal static class SceneMenuBuilder
{
    public static ContextMenuStrip Build(
        IReadOnlyList<Scene> scenes,
        Action<Scene> onApply,
        Action onOpenManager,
        Action onOpenSettings,
        Action onQuit)
    {
        var menu = new ContextMenuStrip();
        var active = SceneEngine.DetectActive(scenes);

        foreach (var scene in scenes)
        {
            var item = new ToolStripMenuItem(scene.Name)
            {
                Image = TrayIconFactory.ColorSwatch(scene.ColorHex),
                Checked = active is not null && active.Id == scene.Id,
                ShortcutKeyDisplayString = scene.Hotkey,
            };
            item.Click += (_, _) => onApply(scene);
            menu.Items.Add(item);
        }

        if (scenes.Count > 0)
            menu.Items.Add(new ToolStripSeparator());

        menu.Items.Add("Ouvrir le gestionnaire", null, (_, _) => onOpenManager());
        menu.Items.Add("Réglages", null, (_, _) => onOpenSettings());
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Quitter", null, (_, _) => onQuit());

        return menu;
    }
}
