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
    /// correspond au motif -like. Renvoie l'identifiant de la sortie qui était par défaut si elle
    /// a changé (pour pouvoir y revenir), sinon null. Ne lève pas si rien ne correspond : la scène
    /// s'applique quand même côté écrans.</summary>
    public static string? SwitchDefaultPlayback(string namePattern)
    {
        using var controller = new CoreAudioController();
        var previous = controller.DefaultPlaybackDevice;
        var device = controller.GetPlaybackDevices(DeviceState.Active)
            .FirstOrDefault(d => !string.IsNullOrEmpty(d.FullName) && LikePattern(d.FullName, namePattern));

        if (device is null || device.Id == previous?.Id) return null;
        return device.SetAsDefault() ? previous?.Id.ToString() : null;
    }

    /// <summary>Remet par défaut la sortie désignée par <see cref="SwitchDefaultPlayback"/>.</summary>
    public static void SetDefaultPlayback(string deviceId)
    {
        using var controller = new CoreAudioController();
        controller.GetPlaybackDevices(DeviceState.Active)
            .FirstOrDefault(d => d.Id.ToString() == deviceId)
            ?.SetAsDefault();
    }

    private static bool LikePattern(string name, string pattern)
    {
        var regex = "^" + Regex.Escape(pattern).Replace("\\*", ".*").Replace("\\?", ".") + "$";
        return Regex.IsMatch(name, regex, RegexOptions.IgnoreCase);
    }
}
