using System.Diagnostics;
using System.Runtime.InteropServices;
using DisplayScenes.Core.Audio;
using DisplayScenes.Core.Platform;

namespace DisplayScenes.EngineTest;

/// <summary>Fait une capture de diagnostic sur cette machine. Lecture seule.</summary>
public static class Diagnostics
{
    public static DiagnosticCapture Capture(bool keepRealNames)
    {
        var timings = new List<CallTiming>();

        var topology = Timed(timings, "écrans : sorties connues et écrans allumés", WindowsTopologyReader.Capture);
        var modes = Timed(timings, "écrans : modes des écrans allumés", WindowsTopologyReader.CaptureModesOfActivePaths);
        var audio = CaptureAudio(timings, keepRealNames);
        if (!keepRealNames) topology = WithoutModelNames(topology);

        return new DiagnosticCapture(
            FormatVersion: DiagnosticCaptureFile.CurrentFormatVersion,
            OperatingSystem: RuntimeInformation.OSDescription,
            Runtime: RuntimeInformation.FrameworkDescription,
            topology, modes, audio, timings);
    }

    /// <summary>Remplace ce qui désigne le matériel (fabricant, modèle, nom) par des pseudonymes.
    /// Deux écrans du même modèle gardent le même pseudonyme, et un champ que Windows n'a pas su
    /// lire reste vide : ce sont les deux choses dont les tests ont besoin.</summary>
    private static TopologySnapshot WithoutModelNames(TopologySnapshot topology)
    {
        var ranks = new Dictionary<(string?, int?, string?), int>();

        return topology with
        {
            Targets = topology.Targets.Select(target =>
            {
                var model = (target.EdidManufacturerCode, target.EdidProductCode, target.FriendlyName);
                if (!ranks.TryGetValue(model, out var rank)) ranks[model] = rank = ranks.Count + 1;

                return target with
                {
                    EdidManufacturerCode = target.EdidManufacturerCode is null ? null : "ECR",
                    EdidProductCode = target.EdidProductCode is null ? null : rank,
                    FriendlyName = target.FriendlyName is null ? null : $"Écran modèle {rank}",
                };
            }).ToList(),
        };
    }

    private static T Timed<T>(List<CallTiming> timings, string call, Func<T> read)
    {
        var watch = Stopwatch.StartNew();
        var result = read();
        timings.Add(new CallTiming(call, Math.Round(watch.Elapsed.TotalMilliseconds, 1)));
        return result;
    }

    private static AudioSnapshot CaptureAudio(List<CallTiming> timings, bool keepNames)
    {
        try
        {
            var outputs = new WindowsAudioOutputs();
            var active = Timed(timings, "audio : liste des sorties", outputs.ListActive).Where(o => o.Name.Length > 0).ToList();
            var defaultId = Timed(timings, "audio : sortie par défaut", outputs.DefaultId);

            var names = active.Select(o => o.Name).ToList();
            var defaultIndex = active.FindIndex(o => o.Id == defaultId);
            var shown = keepNames ? names : names.Select((_, index) => $"Sortie audio {index + 1}").ToList();
            return new AudioSnapshot(shown, defaultIndex >= 0 ? defaultIndex : null, ReadError: null);
        }
        catch (Exception ex)
        {
            return new AudioSnapshot(Array.Empty<string>(), null, $"{ex.GetType().Name} ({ex.Message})");
        }
    }
}
