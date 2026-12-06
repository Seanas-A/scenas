using DisplayScenes.Core.Audio;
using DisplayScenes.Core.Models;
using DisplayScenes.Core.DisplayRegistry;
using DisplayScenes.Core.Storage;

namespace DisplayScenes.Core;

/// <summary>Orchestre écrans + audio pour une scène, et compare une liste de scènes à l'état réel.
/// Scanne et sauvegarde le registre d'écrans à chaque opération : source unique de vérité, jamais
/// d'état mémorisé en dehors de ça.</summary>
public static class SceneEngine
{
    /// <summary>Applique la scène. Retourne les annonces du résolveur (écran manquant, principal
    /// choisi automatiquement...) : jamais silencieux, même en cas de succès.</summary>
    public static List<string> Apply(Scene scene)
    {
        var scan = DisplayRegistryScanner.Scan(DisplayRegistryStore.Load());
        DisplayRegistryStore.Save(scan.Registry);

        var notices = new List<string>(scan.Notices);
        notices.AddRange(SceneResolver.Apply(scene, scan.LiveTargetsByEntryId));

        if (!string.IsNullOrWhiteSpace(scene.AudioNamePattern))
            AudioEngine.TrySetDefaultPlayback(scene.AudioNamePattern);

        return notices;
    }

    /// <summary>Un scan matériel déjà fait, à faire circuler plutôt que refaire : DetectActive/
    /// RequiresWatchdog/IsDisconnectedFromCurrent interrogent sinon Windows (CCD) et réécrivent le
    /// registre sur disque à chaque appel — correct un par un, mais une boucle sur N cartes ou,
    /// pire, chaque MouseMove d'un glisser dans l'éditeur en refait N ou des centaines, de façon
    /// synchrone sur le thread d'interface. L'appelant UI fait un seul Snapshot() par rendu/
    /// ouverture et le réutilise pour toute la boucle.</summary>
    public sealed record DisplaySnapshot(
        DisplayRegistryScanner.ScanResult Scan,
        HashSet<string> ActiveEntryIds,
        string? ActivePrimaryEntryId);

    public static DisplaySnapshot Snapshot()
    {
        var scan = DisplayRegistryScanner.Scan(DisplayRegistryStore.Load());
        DisplayRegistryStore.Save(scan.Registry);
        return new DisplaySnapshot(
            scan,
            SceneResolver.GetActiveEntryIds(scan.LiveTargetsByEntryId),
            SceneResolver.GetActivePrimaryEntryId(scan.LiveTargetsByEntryId));
    }

    /// <summary>La scène actuellement active, ou null si l'état réel ne correspond à aucune scène
    /// connue (ex. changé depuis les Paramètres Windows). Auto-réparant : ne dépend d'aucun état
    /// mémorisé, relit toujours la topologie réelle (sauf si un snapshot déjà fait est fourni).</summary>
    public static Scene? DetectActive(IEnumerable<Scene> scenes) => DetectActive(scenes, Snapshot());

    public static Scene? DetectActive(IEnumerable<Scene> scenes, DisplaySnapshot snapshot)
    {
        foreach (var scene in scenes)
        {
            var desiredOn = scene.OnEntryIds.ToHashSet();
            if (!desiredOn.SetEquals(snapshot.ActiveEntryIds))
                continue;

            if (scene.PrimaryEntryId is { } primaryEntryId &&
                !string.Equals(primaryEntryId, snapshot.ActivePrimaryEntryId, StringComparison.OrdinalIgnoreCase))
                continue;

            return scene;
        }

        return null;
    }

    /// <summary>Vrai si le filet de sécurité (watchdog) doit s'armer à l'application de cette
    /// scène : soit elle ne partage aucun écran actif avec l'état courant (bascule par un instant
    /// où plus rien de ce qu'on voit actuellement ne reste affiché), soit un des écrans qu'elle
    /// touche est marqué à risque dans le registre (vrai par défaut pour tout nouvel écran).
    /// Décision d'armement uniquement — pas un indicateur à afficher en permanence sur une carte,
    /// puisque presque toute scène est concernée tant que les écrans gardent leur drapeau par
    /// défaut (cf. IsDisconnectedFromCurrent pour l'information affichable).</summary>
    public static bool RequiresWatchdog(Scene scene) => RequiresWatchdog(scene, Snapshot());

    public static bool RequiresWatchdog(Scene scene, DisplaySnapshot snapshot)
    {
        if (scene.DisableWatchdog) return false;

        var desiredOn = scene.OnEntryIds.ToHashSet();
        if (!snapshot.ActiveEntryIds.Overlaps(desiredOn)) return true;

        var touchedEntryIds = snapshot.ActiveEntryIds.Union(desiredOn);
        return snapshot.Scan.Registry.Any(e => touchedEntryIds.Contains(e.Id) && e.IsRisky);
    }

    /// <summary>Vrai si cette scène ne partage aucun écran actif avec l'état courant : l'info
    /// affichable (carte, éditeur) sur une bascule totale, distincte de RequiresWatchdog qui
    /// inclut aussi le drapeau par écran et serait presque toujours vrai si affiché partout.</summary>
    public static bool IsDisconnectedFromCurrent(Scene scene) => IsDisconnectedFromCurrent(scene, Snapshot());

    public static bool IsDisconnectedFromCurrent(Scene scene, DisplaySnapshot snapshot)
    {
        var desiredOn = scene.OnEntryIds.ToHashSet();
        return !snapshot.ActiveEntryIds.Overlaps(desiredOn);
    }
}
