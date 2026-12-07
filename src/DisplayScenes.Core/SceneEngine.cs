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
    /// <summary>Une lecture de l'état réel des écrans et de l'audio, à faire circuler plutôt qu'à
    /// refaire : l'interface en prend une par affichage et la réutilise pour toutes ses cartes.</summary>
    public sealed record SystemSnapshot(DisplayRegistryScanner.ScanResult Scan, IReadOnlyList<DisplayStatus> Statuses, AudioState Audio)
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

    public static SystemSnapshot Snapshot()
    {
        var scan = DisplayRegistryScanner.Scan(DisplayRegistryStore.Load());
        DisplayRegistryStore.Save(scan.Registry);
        return new SystemSnapshot(scan, DisplayRegistryQuery.GetStatuses(scan), ReadAudio());
    }

    /// <summary>L'état de l'audio. Si Windows ne le donne pas, aucune sortie n'est connue : les
    /// écrans, eux, restent utilisables.</summary>
    public static AudioState ReadAudio()
    {
        try { return AudioEngine.Windows.Read(); }
        catch (AudioOutputException) { return AudioState.Unknown; }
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

    /// <summary>Met par défaut la sortie audio de la scène, sans toucher aux écrans. Renvoie ce
    /// qui est à signaler (sortie introuvable, refus de Windows).</summary>
    public static IReadOnlyList<string> ApplyAudio(Scene scene)
    {
        var notices = new List<string>();
        SwitchAudio(scene, displaysChanged: false, notices);
        return notices;
    }

    /// <summary>Remet les écrans et la sortie audio comme ils étaient avant la bascule.</summary>
    public static void Restore(PreviousState before)
    {
        WindowsTopologyWriter.Restore(before.Displays);
        if (before.AudioDeviceId is { } deviceId)
            AudioEngine.Windows.SetDefaultPlayback(deviceId);
    }

    /// <summary>La scène en place, ou null si l'état réel ne correspond à aucune.</summary>
    public static Scene? DetectActive(IEnumerable<Scene> scenes) => DetectActive(scenes, Snapshot());

    public static Scene? DetectActive(IEnumerable<Scene> scenes, SystemSnapshot snapshot) =>
        scenes.FirstOrDefault(scene => IsInPlace(scene, snapshot));

    /// <summary>Vrai si appliquer la scène ne changerait rien : mêmes écrans allumés, mêmes
    /// places, mêmes modes, même écran principal, et sa sortie audio déjà par défaut.</summary>
    public static bool IsInPlace(Scene scene, SystemSnapshot snapshot) =>
        TryPlan(scene, snapshot)?.IsInPlace(snapshot.Statuses) == true
        && snapshot.Audio.IsInPlace(scene.AudioNamePattern);

    /// <summary>Demande à Windows s'il accepterait cette scène, sans rien appliquer.</summary>
    public static bool Validate(Scene scene, SystemSnapshot snapshot) =>
        WindowsTopologyWriter.Validate(ScenePlanner.Plan(scene, snapshot.Statuses), snapshot.Scan);

    /// <summary>Vrai si cette scène ne partage aucun écran allumé avec l'état courant : c'est
    /// l'information affichée sur une carte ou dans l'éditeur.</summary>
    public static bool IsDisconnectedFromCurrent(Scene scene, SystemSnapshot snapshot) =>
        !snapshot.ActiveEntryIds.Overlaps(scene.OnEntryIds);

    private static ScenePlan? TryPlan(Scene scene, SystemSnapshot snapshot)
    {
        try { return ScenePlanner.Plan(scene, snapshot.Statuses); }
        catch (DisplaySceneException) { return null; }
    }
}
