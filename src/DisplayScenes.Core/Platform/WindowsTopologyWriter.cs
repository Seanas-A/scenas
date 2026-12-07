using System.Drawing;
using DisplayScenes.Core.DisplayRegistry;
using WindowsDisplayAPI.DisplayConfig;
using WindowsDisplayAPI.Native.DisplayConfig;

namespace DisplayScenes.Core.Platform;

/// <summary>L'état réel des écrans à un instant donné, gardé pour pouvoir y revenir.</summary>
public sealed class DisplayBackup
{
    internal DisplayBackup(PathInfo[] paths) => Paths = paths;
    internal PathInfo[] Paths { get; }
}

/// <summary>
/// Le seul endroit qui change les écrans dans Windows. Traduit un <see cref="ScenePlan"/> en
/// demande Windows : un écran déjà allumé dans le mode voulu garde ses réglages tels quels (seule
/// sa place change) ; tout autre écran est décrit par sa taille et sa fréquence, et Windows
/// complète le reste. Un écran déjà allumé garde son orientation et son mode d'étirement.
/// </summary>
public static class WindowsTopologyWriter
{
    /// <summary>Demande à Windows s'il accepterait ce plan, sans rien appliquer.</summary>
    public static bool Validate(ScenePlan plan, DisplayRegistryScanner.ScanResult scan) =>
        PathInfo.ValidatePathInfos(ToPaths(plan, scan), allowChanges: true);

    public static void Apply(ScenePlan plan, DisplayRegistryScanner.ScanResult scan) => Apply(ToPaths(plan, scan));

    public static DisplayBackup Backup() => new(PathInfo.GetActivePaths());

    public static void Restore(DisplayBackup backup) => Apply(backup.Paths);

    // saveToDatabase : Windows retient la disposition pour ce jeu d'écrans, elle survit à un
    // redémarrage. forceModeEnumeration : Windows complète lui-même les réglages fins du signal.
    private static void Apply(IReadOnlyList<PathInfo> paths) =>
        PathInfo.ApplyPathInfos(paths, allowChanges: true, saveToDatabase: true, forceModeEnumeration: true);

    private static List<PathInfo> ToPaths(ScenePlan plan, DisplayRegistryScanner.ScanResult scan)
    {
        var activePaths = PathInfo.GetActivePaths();

        var screens = plan.Screens.Select(screen =>
        {
            var target = scan.LiveTargetsByEntryId[screen.EntryId];
            var path = activePaths.FirstOrDefault(p => p.TargetsInfo.Any(t => IsSameTarget(t.DisplayTarget, target)));
            var current = path?.TargetsInfo.First(t => IsSameTarget(t.DisplayTarget, target));
            return (Screen: screen, Target: target, Path: path, Current: current);
        }).ToList();

        // Chaque écran du plan a sa propre image (« source ») sur sa carte graphique. Un écran
        // déjà allumé garde la sienne ; les autres prennent le premier numéro libre.
        var sources = new Dictionary<string, PathDisplaySource>();
        bool IsTaken(PathDisplayAdapter adapter, uint sourceId) =>
            sources.Values.Any(taken => taken.Adapter.Equals(adapter) && taken.SourceId == sourceId);

        foreach (var (screen, _, path, _) in screens)
            if (path is not null && !IsTaken(path.DisplaySource.Adapter, path.DisplaySource.SourceId))
                sources[screen.EntryId] = path.DisplaySource;

        foreach (var (screen, target, _, _) in screens.Where(s => !sources.ContainsKey(s.Screen.EntryId)))
        {
            uint sourceId = 0;
            while (IsTaken(target.Adapter, sourceId)) sourceId++;
            sources[screen.EntryId] = new PathDisplaySource(target.Adapter, sourceId);
        }

        return screens.Select(s =>
        {
            var (screen, target, path, current) = s;
            var size = new Size(screen.Mode.Width, screen.Mode.Height);

            var alreadyInMode = path is not null && current is not null && screen.IsMode(
                path.Resolution.Width, path.Resolution.Height, current.SignalInfo.VerticalSyncFrequencyInMillihertz / 1000.0);

            var targetInfo = alreadyInMode
                ? current!
                : new PathTargetInfo(target, SignalFor(screen, target, scan),
                    current?.Rotation ?? DisplayConfigRotation.Identity,
                    current?.Scaling ?? DisplayConfigScaling.Identity);

            return new PathInfo(sources[screen.EntryId], new Point(screen.X, screen.Y), size,
                path?.PixelFormat ?? DisplayConfigPixelFormat.PixelFormat32Bpp, new[] { targetInfo });
        }).ToList();
    }

    /// <summary>Le mode préféré de l'écran est demandé avec ses réglages exacts, tels qu'il les
    /// annonce ; tout autre mode est décrit par sa taille et sa fréquence.</summary>
    private static PathTargetSignalInfo SignalFor(PlannedScreen screen, PathDisplayTarget target, DisplayRegistryScanner.ScanResult scan)
    {
        var preferred = scan.Registry.First(entry => entry.Id == screen.EntryId).PreferredMode;
        if (screen.Mode == preferred) return target.PreferredSignalMode;

        var size = new Size(screen.Mode.Width, screen.Mode.Height);
        return new PathTargetSignalInfo(size, size, (ulong)screen.Mode.RefreshRateHz * 1000UL, target.PreferredSignalMode.ScanLineOrdering);
    }

    private static bool IsSameTarget(PathDisplayTarget a, PathDisplayTarget b) =>
        a.Adapter.Equals(b.Adapter) && a.TargetId == b.TargetId;
}
