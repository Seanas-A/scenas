using DisplayScenes.Core.Display;
using WindowsDisplayAPI.DisplayConfig;

namespace DisplayScenes.Core.DisplayRegistry;

/// <summary>Met à jour le registre d'écrans à partir de l'état réel de Windows. L'identité d'un
/// écran est son EDID (constructeur+modèle) : vérifié stable à travers un changement de port,
/// contrairement à l'identifiant de connecteur de Windows qui en dépend. Limite connue et
/// assumée : sans numéro de série EDID (nos 3 écrans n'en exposent pas), deux unités strictement
/// identiques connectées en même temps ne peuvent être distinguées que par un suffixe arbitraire
/// (#2, #3...) — annoncé bruyamment plutôt que deviné en silence.</summary>
public static class DisplayRegistryScanner
{
    public sealed record ScanResult(
        List<DisplayRegistryEntry> Registry,
        Dictionary<string, PathDisplayTarget> LiveTargetsByEntryId,
        List<string> Notices);

    public static ScanResult Scan(List<DisplayRegistryEntry> registry)
    {
        var notices = new List<string>();
        var updated = registry.ToList();
        var liveTargetsByEntryId = new Dictionary<string, PathDisplayTarget>();

        var activePaths = PathInfo.GetActivePaths().Where(p => p.TargetsInfo.Length > 0).ToList();
        var catalog = PathDisplayTarget.GetDisplayTargets().DistinctBy(t => (t.Adapter, t.TargetId)).ToList();

        foreach (var group in catalog.GroupBy(BaseKey))
        {
            var targetsWithSameEdid = group.OrderBy(t => t.TargetId).ToList();
            if (targetsWithSameEdid.Count > 1)
                notices.Add($"{targetsWithSameEdid.Count} écrans avec le même EDID ('{SafeFriendlyName(targetsWithSameEdid[0])}') détectés simultanément : assignation par ordre arbitraire, à vérifier.");

            for (var index = 0; index < targetsWithSameEdid.Count; index++)
            {
                var target = targetsWithSameEdid[index];
                var id = index == 0 ? group.Key : $"{group.Key}#{index + 1}";

                var entry = updated.FirstOrDefault(e => e.Id == id);
                if (entry is null)
                {
                    entry = new DisplayRegistryEntry { Id = id, EdidFriendlyName = SafeFriendlyName(target) };
                    updated.Add(entry);
                    notices.Add($"Nouvel écran enregistré : {entry.EdidFriendlyName}.");
                }

                entry.LastSeen = DateTimeOffset.Now;
                entry.PreferredMode = ReadPreferredMode(target) ?? entry.PreferredMode;
                var active = activePaths.FirstOrDefault(p => p.TargetsInfo.Any(t =>
                    t.DisplayTarget.Adapter.Equals(target.Adapter) && t.DisplayTarget.TargetId == target.TargetId));
                if (active is not null)
                {
                    entry.LastKnownResolutionWidth = active.Resolution.Width;
                    entry.LastKnownResolutionHeight = active.Resolution.Height;
                    entry.LastKnownRefreshRateHz = active.TargetsInfo[0].SignalInfo.VerticalSyncFrequencyInMillihertz / 1000.0;

                    // Lister les modes coûte quelques dizaines de millisecondes par écran : on ne
                    // le refait que si la liste gardée ne connaît pas la résolution en cours.
                    var current = new DisplayMode(active.Resolution.Width, active.Resolution.Height,
                        (int)Math.Round(entry.LastKnownRefreshRateHz.Value));
                    if (entry.KnownModes.All(mode => mode.Size != current.Size))
                        entry.KnownModes = ReadModes(active).Append(current).Distinct().ToList();
                }

                liveTargetsByEntryId[id] = target;
            }
        }

        return new ScanResult(updated, liveTargetsByEntryId, notices);
    }

    private static DisplayMode? ReadPreferredMode(PathDisplayTarget target)
    {
        try
        {
            var size = target.PreferredResolution;
            var hz = (int)Math.Round(target.PreferredSignalMode.VerticalSyncFrequencyInMillihertz / 1000.0);
            return new DisplayMode(size.Width, size.Height, hz);
        }
        catch (Exception) { return null; } // sortie sans EDID : pas de mode préféré
    }

    private static IEnumerable<DisplayMode> ReadModes(PathInfo active)
    {
        try
        {
            return active.DisplaySource.ToDisplayDevices()
                .SelectMany(device => device.GetPossibleSettings())
                .Where(setting => !setting.IsInterlaced)
                .Select(setting => new DisplayMode(setting.Resolution.Width, setting.Resolution.Height, setting.Frequency))
                .ToList();
        }
        catch (Exception) { return Array.Empty<DisplayMode>(); }
    }

    private static string BaseKey(PathDisplayTarget target) => $"{target.EDIDManufactureCode}:{target.EDIDProductCode}";

    private static string SafeFriendlyName(PathDisplayTarget target)
    {
        try { return target.FriendlyName; }
        catch (Exception) { return $"(sans nom, cible #{target.TargetId})"; }
    }
}
