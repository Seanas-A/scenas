using DisplayScenes.Core.Storage;
using WindowsDisplayAPI;
using WindowsDisplayAPI.DisplayConfig;

namespace DisplayScenes.Core.DisplayRegistry;

/// <summary>Point d'entrée en lecture pour l'UI : état courant de tous les écrans du registre,
/// et modes résolution/fréquence disponibles pour un écran précis. Les surcharges sans scan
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

    /// <summary>Couples résolution/fréquence que l'écran supporte réellement (énumération GDI), ou
    /// une liste réduite à sa seule résolution préférée EDID s'il n'est pas actuellement allumé —
    /// Windows ne permet d'énumérer les modes complets que pour un écran actif.</summary>
    public static List<(int Width, int Height, int RefreshRateHz)> GetSupportedModes(string displayRegistryEntryId) =>
        GetSupportedModes(displayRegistryEntryId, DisplayRegistryScanner.Scan(DisplayRegistryStore.Load()));

    public static List<(int Width, int Height, int RefreshRateHz)> GetSupportedModes(string displayRegistryEntryId, DisplayRegistryScanner.ScanResult scan)
    {
        if (!scan.LiveTargetsByEntryId.TryGetValue(displayRegistryEntryId, out var target))
            return new List<(int, int, int)>();

        var activePath = PathInfo.GetActivePaths()
            .FirstOrDefault(p => p.TargetsInfo.Any(t => t.DisplayTarget.Adapter.Equals(target.Adapter) && t.DisplayTarget.TargetId == target.TargetId));

        if (activePath is null)
        {
            var preferred = target.PreferredResolution;
            return new List<(int, int, int)> { (preferred.Width, preferred.Height, (int)(target.PreferredSignalMode.VerticalSyncFrequencyInMillihertz / 1000)) };
        }

        return activePath.DisplaySource.ToDisplayDevices()
            .SelectMany(device => device.GetPossibleSettings())
            .Select(s => (s.Resolution.Width, s.Resolution.Height, s.Frequency))
            .Distinct()
            .OrderByDescending(m => m.Item1 * m.Item2)
            .ThenByDescending(m => m.Item3)
            .ToList();
    }
}
