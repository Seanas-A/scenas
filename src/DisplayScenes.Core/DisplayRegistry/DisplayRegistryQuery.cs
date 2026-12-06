using DisplayScenes.Core.Storage;
using WindowsDisplayAPI;
using WindowsDisplayAPI.DisplayConfig;

namespace DisplayScenes.Core.DisplayRegistry;

/// <summary>Point d'entrée en lecture pour l'UI : état courant de tous les écrans du registre.
/// Les surcharges sans scan
/// scannent et sauvegardent le registre à chaque appel ; celles qui prennent un ScanResult déjà
/// calculé (cf. SceneEngine.Snapshot) l'évitent, pour ne pas refaire la même lecture matérielle et
/// la même écriture disque une fois par carte ou par écran affiché.</summary>
public static class DisplayRegistryQuery
{
    public static List<DisplayStatus> GetStatuses()
    {
        var scan = DisplayRegistryScanner.Scan(DisplayRegistryStore.Load());
        DisplayRegistryStore.Save(scan.Registry);
        return GetStatuses(scan);
    }

    public static List<DisplayStatus> GetStatuses(DisplayRegistryScanner.ScanResult scan)
    {
        var activePaths = PathInfo.GetActivePaths().Where(p => p.TargetsInfo.Length > 0).ToList();

        return scan.Registry.Select(entry =>
        {
            var hasLiveTarget = scan.LiveTargetsByEntryId.TryGetValue(entry.Id, out var target);
            var activePath = hasLiveTarget
                ? activePaths.FirstOrDefault(p => p.TargetsInfo.Any(t =>
                    t.DisplayTarget.Adapter.Equals(target!.Adapter) && t.DisplayTarget.TargetId == target.TargetId))
                : null;

            return new DisplayStatus(
                entry,
                IsConnectedNow: hasLiveTarget,
                IsActiveNow: activePath is not null,
                IsPrimaryNow: activePath?.IsGDIPrimary ?? false,
                CurrentResolutionWidth: activePath?.Resolution.Width,
                CurrentResolutionHeight: activePath?.Resolution.Height,
                CurrentRefreshRateHz: activePath is not null
                    ? activePath.TargetsInfo[0].SignalInfo.VerticalSyncFrequencyInMillihertz / 1000.0
                    : null,
                CurrentPositionX: activePath?.Position.X ?? 0,
                CurrentPositionY: activePath?.Position.Y ?? 0);
        }).ToList();
    }
}
