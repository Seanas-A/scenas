using System.Runtime.InteropServices;

namespace DisplayScenes.Core.Hotkeys;

/// <summary>
/// P/Invoke minimal pour les raccourcis clavier globaux. Pas de fenêtre ici : l'appelant (le
/// process tray, qui a déjà une boucle de messages WinForms) fournit un HWND et lit lui-même
/// WM_HOTKEY depuis son WndProc.
/// </summary>
public static class GlobalHotkey
{
    public const int WM_HOTKEY = 0x0312;

    [Flags]
    public enum Modifiers
    {
        None = 0,
        Alt = 0x1,
        Control = 0x2,
        Shift = 0x4,
        Win = 0x8,
    }

    [DllImport("user32.dll", SetLastError = true)]
    public static extern bool RegisterHotKey(IntPtr hWnd, int id, Modifiers modifiers, uint virtualKey);

    [DllImport("user32.dll", SetLastError = true)]
    public static extern bool UnregisterHotKey(IntPtr hWnd, int id);
}
