namespace DisplayScenes.Core.Audio;

/// <summary>Une sortie de lecture active : son identifiant Windows et le nom montré à
/// l'utilisateur.</summary>
public sealed record AudioOutput(string Id, string Name);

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
