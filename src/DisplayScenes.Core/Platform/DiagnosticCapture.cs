using DisplayScenes.Core.Display;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace DisplayScenes.Core.Platform;

/// <summary>Une capture de diagnostic : tout ce que Windows renvoie sur une machine, avec la durée
/// de chaque appel. Format stable (<see cref="FormatVersion"/>), relu tel quel par les tests.</summary>
public sealed record DiagnosticCapture(
    int FormatVersion,
    string OperatingSystem,
    string Runtime,
    TopologySnapshot Topology,
    IReadOnlyList<IReadOnlyList<DisplayMode>> ModesOfActivePaths,
    AudioSnapshot Audio,
    IReadOnlyList<CallTiming> Timings);

/// <summary>Les sorties audio actives et celle par défaut (son rang dans la liste, ou null).</summary>
public sealed record AudioSnapshot(IReadOnlyList<string> PlaybackDevices, int? DefaultIndex, string? ReadError);

public sealed record CallTiming(string Call, double Milliseconds);

/// <summary>Lecture et écriture d'une capture de diagnostic en JSON.</summary>
public static class DiagnosticCaptureFile
{
    public const int CurrentFormatVersion = 1;

    public static string ToJson(DiagnosticCapture capture) => JsonSerializer.Serialize(capture, Options);

    public static DiagnosticCapture FromJson(string json) =>
        JsonSerializer.Deserialize<DiagnosticCapture>(json, Options)
        ?? throw new InvalidDataException("Capture de diagnostic vide.");

    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping, // garder les accents lisibles
    };
}
