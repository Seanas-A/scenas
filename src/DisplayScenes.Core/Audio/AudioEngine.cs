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

    /// <summary>Les sorties actives qui portent un nom, et celle qui est par défaut.</summary>
    public AudioState Read() =>
        new(_outputs.ListActive().Where(o => o.Name.Length > 0).ToList(), _outputs.DefaultId());

    /// <summary>Met par défaut la première sortie active dont le nom correspond au motif
    /// (« * » et « ? » admis, casse ignorée). Si aucune ne correspond, réessaie pendant
    /// <paramref name="patience"/> avant de renoncer.</summary>
    public AudioSwitch SwitchDefaultPlayback(string namePattern, TimeSpan patience)
    {
        var state = Read();
        for (var waited = TimeSpan.Zero; state.Find(namePattern) is null && waited < patience; waited += PollInterval)
        {
            _pause(PollInterval);
            state = Read();
        }

        if (state.Find(namePattern) is not { } output) return new AudioSwitch(Found: false, PreviousId: null);
        if (output.Id == state.DefaultId) return new AudioSwitch(Found: true, PreviousId: null);

        _outputs.SetDefault(output.Id);
        return new AudioSwitch(Found: true, state.DefaultId);
    }

    /// <summary>Remet par défaut la sortie que <see cref="SwitchDefaultPlayback"/> a remplacée,
    /// si elle est toujours là.</summary>
    public void SetDefaultPlayback(string deviceId)
    {
        if (_outputs.ListActive().Any(o => o.Id == deviceId))
            _outputs.SetDefault(deviceId);
    }

    public static bool Matches(string name, string pattern)
    {
        var regex = "^" + Regex.Escape(pattern).Replace("\\*", ".*").Replace("\\?", ".") + "$";
        return name.Length > 0 && Regex.IsMatch(name, regex, RegexOptions.IgnoreCase);
    }
}
