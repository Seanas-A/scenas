using DisplayScenes.Core.DisplayRegistry;
using DisplayScenes.Core.Models;

namespace DisplayScenes.Core.Audio;

/// <summary>Une sortie de lecture active : son identifiant Windows et le nom montré à
/// l'utilisateur. <see cref="ScreenModelKey"/> : pour la sortie audio d'un écran (HDMI,
/// DisplayPort), le modèle de cet écran, écrit comme la clé du registre des écrans
/// (« fabricant:produit ») ; null pour toute autre sortie.</summary>
public sealed record AudioOutput(string Id, string Name, string? ScreenModelKey = null);

/// <summary>Une lecture de l'audio : les sorties actives, dans l'ordre du système, et celle qui
/// est par défaut.</summary>
public sealed record AudioState(IReadOnlyList<AudioOutput> Outputs, string? DefaultId)
{
    /// <summary>Quand l'audio n'a pas pu être lu : aucune sortie connue.</summary>
    public static AudioState Unknown { get; } = new(Array.Empty<AudioOutput>(), null);

    public AudioOutput? Default => Outputs.FirstOrDefault(o => o.Id == DefaultId);

    /// <summary>La sortie qu'un motif désigne : la première active dont le nom correspond.</summary>
    public AudioOutput? Find(string namePattern) =>
        Outputs.FirstOrDefault(o => AudioEngine.Matches(o.Name, namePattern));

    /// <summary>Vrai si demander ce motif ne changerait rien : il est vide, il ne désigne aucune
    /// sortie active, ou sa sortie est déjà par défaut.</summary>
    public bool IsInPlace(string namePattern) =>
        string.IsNullOrWhiteSpace(namePattern) || Find(namePattern) is not { } wanted || wanted.Id == DefaultId;

    /// <summary>Les sorties qu'une scène peut choisir : toutes, sauf celle d'un écran qu'elle
    /// éteint. Une sortie n'est écartée que si c'est certain : tous les écrans allumés de son
    /// modèle sont éteints par la scène (deux écrans identiques ne se distinguent pas).</summary>
    public IReadOnlyList<AudioOutput> OfferedTo(IEnumerable<DisplayPlacement> placements, IEnumerable<DisplayStatus> statuses)
    {
        var keptOn = placements.Where(p => p.On).Select(p => p.DisplayRegistryEntryId).ToHashSet();
        var lit = statuses.Where(s => s.IsActiveNow).Select(s => s.Entry).ToList();

        bool IsOfScreenTurnedOff(AudioOutput output)
        {
            var screens = lit.Where(entry => entry.ModelKey == output.ScreenModelKey).ToList();
            return screens.Count > 0 && screens.All(entry => !keptOn.Contains(entry.Id));
        }

        return Outputs.Where(o => o.ScreenModelKey is null || !IsOfScreenTurnedOff(o)).ToList();
    }
}

/// <summary>Ce que le moteur demande au système pour l'audio. Seul l'adaptateur Windows
/// l'implémente ; les tests en fournissent un faux.</summary>
public interface IAudioOutputs
{
    /// <summary>Les sorties de lecture actives, dans l'ordre du système.</summary>
    IReadOnlyList<AudioOutput> ListActive();

    /// <summary>L'identifiant de la sortie de lecture par défaut, ou null s'il n'y en a aucune.</summary>
    string? DefaultId();

    /// <summary>Fait de cette sortie la sortie de lecture par défaut. Ne touche pas au
    /// périphérique de communication.</summary>
    void SetDefault(string id);
}

/// <summary>Le système a refusé ou raté un appel audio.</summary>
public sealed class AudioOutputException : Exception
{
    public AudioOutputException(string message, Exception inner) : base(message, inner) { }
}
