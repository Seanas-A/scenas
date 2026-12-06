using System.Text.RegularExpressions;
using AudioSwitcher.AudioApi;
using AudioSwitcher.AudioApi.CoreAudio;

namespace DisplayScenes.Core.Audio;

/// <summary>
/// Change la sortie de lecture par défaut. Ne touche JAMAIS au périphérique de communication
/// (Discord garde sa propre logique) : CoreAudioDevice.SetAsDefault() ne couvre que les rôles
/// Console + Multimedia, jamais Communications — comportement vérifié en conditions réelles.
/// </summary>
public static class AudioEngine
{
    public static IReadOnlyList<string> ListPlaybackDeviceNames()
    {
        using var controller = new CoreAudioController();
        return controller.GetPlaybackDevices(DeviceState.Active)
            .Select(d => d.FullName)
            .Where(n => !string.IsNullOrEmpty(n))
            .ToList();
    }

    public static string? GetCurrentDefaultPlaybackName()
    {
        using var controller = new CoreAudioController();
        return controller.DefaultPlaybackDevice?.FullName;
    }

    /// <summary>Bascule la sortie de lecture par défaut vers le premier appareil dont le nom
    /// correspond au motif -like. Ne lève pas si rien ne correspond : la scène s'applique quand
    /// même côté écrans, l'appelant décide s'il faut le signaler.</summary>
    public static bool TrySetDefaultPlayback(string namePattern)
    {
        if (string.IsNullOrWhiteSpace(namePattern))
            return true; // pas de préférence audio pour cette scène : on ne touche à rien.

        using var controller = new CoreAudioController();
        var device = controller.GetPlaybackDevices(DeviceState.Active)
            .FirstOrDefault(d => !string.IsNullOrEmpty(d.FullName) && LikePattern(d.FullName, namePattern));

        return device is not null && device.SetAsDefault();
    }

    private static bool LikePattern(string name, string pattern)
    {
        var regex = "^" + Regex.Escape(pattern).Replace("\\*", ".*").Replace("\\?", ".") + "$";
        return Regex.IsMatch(name, regex, RegexOptions.IgnoreCase);
    }
}
