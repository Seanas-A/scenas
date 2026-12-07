using System.Text.RegularExpressions;
using DisplayScenes.Core.Platform;

namespace DisplayScenes.Core.Audio;

/// <summary>Ce qu'une bascule audio a fait. <see cref="Found"/> faux : aucune sortie active ne
/// correspond. <see cref="PreviousId"/> renseigné : la sortie par défaut a changé, et c'était
/// celle-là avant.</summary>
public readonly record struct AudioSwitch(bool Found, string? PreviousId);

/// <summary>Choisit et change la sortie de lecture par défaut. Ne touche jamais au périphérique
/// de communication : les logiciels de voix gardent leur propre réglage.</summary>
public sealed class AudioEngine
{
    /// <summary>Le temps laissé à une sortie pour apparaître après un changement d'écrans : la
    /// sortie audio d'un écran n'existe qu'une fois l'écran allumé, un instant plus tard.</summary>
    public static readonly TimeSpan ArrivalPatience = TimeSpan.FromSeconds(5);

    private static readonly TimeSpan PollInterval = TimeSpan.FromMilliseconds(100);

    /// <summary>Le moteur branché sur les vraies sorties de la machine.</summary>
    public static AudioEngine Windows { get; } = new(new WindowsAudioOutputs());

    private readonly IAudioOutputs _outputs;
    private readonly Action<TimeSpan> _pause;

    public AudioEngine(IAudioOutputs outputs, Action<TimeSpan>? pause = null) =>
        (_outputs, _pause) = (outputs, pause ?? Thread.Sleep);

    public IReadOnlyList<string> ListPlaybackDeviceNames() =>
        _outputs.ListActive().Select(o => o.Name).Where(n => n.Length > 0).ToList();

    public string? GetCurrentDefaultPlaybackName()
    {
        var id = _outputs.DefaultId();
        return _outputs.ListActive().FirstOrDefault(o => o.Id == id)?.Name;
    }

    /// <summary>Met par défaut la première sortie active dont le nom correspond au motif
    /// (« * » et « ? » admis, casse ignorée). Si aucune ne correspond, réessaie pendant
    /// <paramref name="patience"/> avant de renoncer.</summary>
    public AudioSwitch SwitchDefaultPlayback(string namePattern, TimeSpan patience)
    {
        var output = Find(namePattern);
        for (var waited = TimeSpan.Zero; output is null && waited < patience; waited += PollInterval)
        {
            _pause(PollInterval);
            output = Find(namePattern);
        }

        if (output is null) return new AudioSwitch(Found: false, PreviousId: null);

        var previous = _outputs.DefaultId();
        if (output.Id == previous) return new AudioSwitch(Found: true, PreviousId: null);

        _outputs.SetDefault(output.Id);
        return new AudioSwitch(Found: true, previous);
    }

    /// <summary>Remet par défaut la sortie que <see cref="SwitchDefaultPlayback"/> a remplacée,
    /// si elle est toujours là.</summary>
    public void SetDefaultPlayback(string deviceId)
    {
        if (_outputs.ListActive().Any(o => o.Id == deviceId))
            _outputs.SetDefault(deviceId);
    }

    private AudioOutput? Find(string namePattern) =>
        _outputs.ListActive().FirstOrDefault(o => Matches(o.Name, namePattern));

    public static bool Matches(string name, string pattern)
    {
        var regex = "^" + Regex.Escape(pattern).Replace("\\*", ".*").Replace("\\?", ".") + "$";
        return name.Length > 0 && Regex.IsMatch(name, regex, RegexOptions.IgnoreCase);
    }
}
