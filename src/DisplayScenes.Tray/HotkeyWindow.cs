using DisplayScenes.Core.Hotkeys;

namespace DisplayScenes.Tray;

/// <summary>Fenêtre invisible qui existe uniquement pour recevoir WM_HOTKEY : RegisterHotKey a
/// besoin d'un HWND, mais la boucle de messages WinForms suffit, pas besoin d'un vrai Form visible.</summary>
internal sealed class HotkeyWindow : NativeWindow, IDisposable
{
    public event Action<int>? HotkeyPressed;

    public HotkeyWindow() => CreateHandle(new CreateParams());

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == GlobalHotkey.WM_HOTKEY)
            HotkeyPressed?.Invoke(m.WParam.ToInt32());
        base.WndProc(ref m);
    }

    public void Dispose() => DestroyHandle();
}
