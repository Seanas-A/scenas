namespace DisplayScenes.Core.Hotkeys;

/// <summary>Convertit le format stocké dans Scene.Hotkey (ex. "Ctrl+Alt+1") vers les modificateurs
/// et le code de touche virtuelle attendus par RegisterHotKey.</summary>
public static class HotkeyParser
{
    public static bool TryParse(string hotkey, out GlobalHotkey.Modifiers modifiers, out uint virtualKey)
    {
        modifiers = GlobalHotkey.Modifiers.None;
        virtualKey = 0;

        if (string.IsNullOrWhiteSpace(hotkey))
            return false;

        var parts = hotkey.Split('+', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (parts.Length < 2)
            return false;

        foreach (var part in parts[..^1])
        {
            modifiers |= part.ToLowerInvariant() switch
            {
                "ctrl" or "control" => GlobalHotkey.Modifiers.Control,
                "alt" => GlobalHotkey.Modifiers.Alt,
                "shift" => GlobalHotkey.Modifiers.Shift,
                "win" => GlobalHotkey.Modifiers.Win,
                _ => GlobalHotkey.Modifiers.None,
            };
        }

        var key = parts[^1];
        virtualKey = ToVirtualKeyCode(key);
        return virtualKey != 0 && modifiers != GlobalHotkey.Modifiers.None;
    }

    private static uint ToVirtualKeyCode(string key)
    {
        if (key.Length == 1)
        {
            var c = char.ToUpperInvariant(key[0]);
            if (c is >= '0' and <= '9') return c; // VK_0..VK_9 == code ASCII
            if (c is >= 'A' and <= 'Z') return c; // VK_A..VK_Z == code ASCII
        }

        if (key.StartsWith("Num", StringComparison.OrdinalIgnoreCase) && key.Length == 4 && char.IsDigit(key[3]))
            return (uint)(0x60 + (key[3] - '0')); // VK_NUMPAD0..9

        if (key.Length is 2 or 3 && key[0] is 'F' or 'f' && int.TryParse(key.AsSpan(1), out var fn) && fn is >= 1 and <= 12)
            return (uint)(0x70 + (fn - 1)); // VK_F1..VK_F12

        return 0;
    }
}
