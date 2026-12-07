using DisplayScenes.Core.Audio;
using DisplayScenes.Core.Display;
using DisplayScenes.Core.DisplayRegistry;
using DisplayScenes.Core.Models;
using DisplayScenes.Core.Platform;
using DisplayScenes.Core.Storage;

namespace DisplayScenes.Core;

/// <summary>Applique une scène (écrans puis audio), sait revenir à l'état d'avant, et dit quelle
/// scène est en place. Rien n'est mémorisé d'un appel à l'autre : l'état réel est relu à chaque
/// fois.</summary>
public static class SceneEngine
{
    /// <summary>Une lecture de l'état réel des écrans, à faire circuler plutôt qu'à refaire :
    /// l'interface en prend une par affichage et la réutilise pour toutes ses cartes.</summary>
    public sealed record DisplaySnapshot(DisplayRegistryScanner.ScanResult Scan, IReadOnlyList<DisplayStatus> Statuses)
    {
        public IReadOnlySet<string> ActiveEntryIds { get; } =
            Statuses.Where(s => s.IsActiveNow).Select(s => s.Entry.Id).ToHashSet();
    }

    /// <summary>L'état réel d'avant une bascule : c'est à lui que revient le filet de sécurité,
    /// qu'il corresponde ou non à une scène.</summary>
    public sealed class PreviousState
    {
        internal PreviousState(DisplayBackup displays, string? audioDeviceId) =>
            (Displays, AudioDeviceId) = (displays, audioDeviceId);

        internal DisplayBackup Displays { get; }
        internal string? AudioDeviceId { get; }
    }

    /// <summary>Le résultat d'une bascule. <see cref="Notices"/> : ce qui a été décidé à la place
    /// de la scène (écran absent...), jamais passé sous silence. <see cref="NeedsConfirmation"/> :
    /// la bascule peut laisser sans image, l'appelant doit revenir à <see cref="Before"/> si
    /// l'utilisateur ne confirme pas.</summary>
    public sealed record AppliedScene(IReadOnlyList<string> Notices, bool NeedsConfirmation, PreviousState Before);

    public static DisplaySnapshot Snapshot()
    {
        var scan = DisplayRegistryScanner.Scan(DisplayRegistryStore.Load());
        DisplayRegistryStore.Save(scan.Registry);
        return new DisplaySnapshot(scan, DisplayRegistryQuery.GetStatuses(scan));
    }

    public static AppliedScene Apply(Scene scene)
    {
        var snapshot = Snapshot();
        var plan = ScenePlanner.Plan(scene, snapshot.Statuses);
        var needsConfirmation = !scene.DisableWatchdog && plan.IsRisky(snapshot.Statuses);

        var displays = WindowsTopologyWriter.Backup();
        var displaysChange = !plan.IsInPlace(snapshot.Statuses);
        if (displaysChange)
            WindowsTopologyWriter.Apply(plan, snapshot.Scan);

        var notices = snapshot.Scan.Notices.Concat(plan.Notices).ToList();
        var previousAudio = SwitchAudio(scene, displaysChange, notices);

        return new AppliedScene(notices, needsConfirmation, new PreviousState(displays, previousAudio));
    }

    /// <summary>Met la sortie audio de la scène par défaut et renvoie celle d'avant si elle a
    /// changé. Les écrans sont déjà en place : un souci audio devient un avis, jamais une erreur
    /// qui ferait perdre l'état auquel revenir.</summary>
    private static string? SwitchAudio(Scene scene, bool displaysChanged, List<string> notices)
    {
        if (string.IsNullOrWhiteSpace(scene.AudioNamePattern)) return null;

        try
        {
            var patience = displaysChanged ? AudioEngine.ArrivalPatience : TimeSpan.Zero;
            var done = AudioEngine.Windows.SwitchDefaultPlayback(scene.AudioNamePattern, patience);
            if (!done.Found)
                notices.Add($"Sortie audio introuvable : « {scene.AudioNamePattern} ». Le son n'a pas changé.");
            return done.PreviousId;
        }
        catch (AudioOutputException ex)
        {
            notices.Add($"{ex.Message} Le son n'a pas changé.");
            return null;
        }
    }

    /// <summary>Remet les écrans et la sortie audio comme ils étaient avant la bascule.</summary>
    public static void Restore(PreviousState before)
    {
        WindowsTopologyWriter.Restore(before.Displays);
        if (before.AudioDeviceId is { } deviceId)
            AudioEngine.Windows.SetDefaultPlayback(deviceId);
    }

    /// <summary>La scène en place, ou null si l'état réel ne correspond à aucune : mêmes écrans
    /// allumés, mêmes places, mêmes modes, même écran principal que ce que la scène demanderait.</summary>
    public static Scene? DetectActive(IEnumerable<Scene> scenes) => DetectActive(scenes, Snapshot());

    public static Scene? DetectActive(IEnumerable<Scene> scenes, DisplaySnapshot snapshot) =>
        scenes.FirstOrDefault(scene => TryPlan(scene, snapshot)?.IsInPlace(snapshot.Statuses) == true);

    /// <summary>Demande à Windows s'il accepterait cette scène, sans rien appliquer.</summary>
    public static bool Validate(Scene scene, DisplaySnapshot snapshot) =>
        WindowsTopologyWriter.Validate(ScenePlanner.Plan(scene, snapshot.Statuses), snapshot.Scan);

    /// <summary>Vrai si cette scène ne partage aucun écran allumé avec l'état courant : c'est
    /// l'information affichée sur une carte ou dans l'éditeur.</summary>
    public static bool IsDisconnectedFromCurrent(Scene scene, DisplaySnapshot snapshot) =>
        !snapshot.ActiveEntryIds.Overlaps(scene.OnEntryIds);

    private static ScenePlan? TryPlan(Scene scene, DisplaySnapshot snapshot)
    {
        try { return ScenePlanner.Plan(scene, snapshot.Statuses); }
        catch (DisplaySceneException) { return null; }
    }
}
