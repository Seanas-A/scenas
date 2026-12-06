using DisplayScenes.Core.Display;
using WindowsDisplayAPI.DisplayConfig;

namespace DisplayScenes.Core.Platform;

/// <summary>Lit l'état des écrans dans Windows et le rend sous forme de données simples
/// (<see cref="TopologySnapshot"/>). Lecture seule : rien n'est appliqué ni modifié.</summary>
public static class WindowsTopologyReader
{
    /// <summary>Une seule lecture cohérente : la liste des écrans connus et celle des écrans
    /// allumés sont prises l'une après l'autre, puis tout le reste se déduit de ces deux listes.</summary>
    public static TopologySnapshot Capture()
    {
        var activePaths = PathInfo.GetActivePaths();
        var targets = PathDisplayTarget.GetDisplayTargets().DistinctBy(t => (t.Adapter, t.TargetId)).ToList();

        // Les cartes graphiques sont numérotées dans un ordre fixe : celui de leur chemin système.
        var adapters = targets.Select(t => t.Adapter)
            .Concat(activePaths.Select(p => p.DisplaySource.Adapter))
            .Distinct()
            .OrderBy(a => Read(() => a.DevicePath) ?? "", StringComparer.Ordinal)
            .ThenBy(a => a.AdapterId.ToString(), StringComparer.Ordinal)
            .ToList();

        TargetRef RefOf(PathDisplayTarget target) => new(adapters.IndexOf(target.Adapter), target.TargetId);

        return new TopologySnapshot(
            targets.Select(target => ReadTarget(target, RefOf(target))).ToList(),
            activePaths.Select(path => new ActivePathSnapshot(
                SourceAdapter: adapters.IndexOf(path.DisplaySource.Adapter),
                SourceId: path.DisplaySource.SourceId,
                Targets: path.TargetsInfo.Select(t => RefOf(t.DisplayTarget)).ToList(),
                PositionX: path.Position.X,
                PositionY: path.Position.Y,
                Width: path.Resolution.Width,
                Height: path.Resolution.Height,
                IsPrimary: path.IsGDIPrimary,
                RefreshRateHz: path.TargetsInfo.Length > 0
                    ? path.TargetsInfo[0].SignalInfo.VerticalSyncFrequencyInMillihertz / 1000.0
                    : null,
                Rotation: path.TargetsInfo.Length > 0 ? path.TargetsInfo[0].Rotation.ToString() : null,
                Scaling: path.TargetsInfo.Length > 0 ? path.TargetsInfo[0].Scaling.ToString() : null,
                IsCloneMember: path.IsCloneMember,
                Scale: WindowsScaling.Read(
                    path.DisplaySource.Adapter.AdapterId.LowPart,
                    path.DisplaySource.Adapter.AdapterId.HighPart,
                    path.DisplaySource.SourceId))).ToList());
    }

    /// <summary>Les modes d'affichage proposés par chaque écran allumé, dans l'ordre des écrans
    /// allumés de <see cref="Capture"/>. Windows ne sait les énumérer que pour un écran allumé.</summary>
    public static IReadOnlyList<IReadOnlyList<DisplayMode>> CaptureModesOfActivePaths() =>
        PathInfo.GetActivePaths()
            .Select(path => (IReadOnlyList<DisplayMode>)path.DisplaySource.ToDisplayDevices()
                .SelectMany(device => device.GetPossibleSettings())
                .Select(setting => new DisplayMode(setting.Resolution.Width, setting.Resolution.Height, setting.Frequency))
                .Distinct()
                .OrderByDescending(mode => (long)mode.Width * mode.Height)
                .ThenByDescending(mode => mode.RefreshRateHz)
                .ToList())
            .ToList();

    /// <summary>Lit un écran champ par champ : certaines lectures échouent pour certaines sorties
    /// (le nom, par exemple, pour une sortie virtuelle sans EDID). Un échec ne fait pas tomber la
    /// capture ; il est noté.</summary>
    private static TargetSnapshot ReadTarget(PathDisplayTarget target, TargetRef reference)
    {
        var errors = new List<string>();

        T? Field<T>(string name, Func<T> read) where T : struct
        {
            try { return read(); }
            catch (Exception ex) { errors.Add($"{name} : {ex.GetType().Name} ({ex.Message})"); return null; }
        }

        string? Text(string name, Func<string> read)
        {
            try { return read(); }
            catch (Exception ex) { errors.Add($"{name} : {ex.GetType().Name} ({ex.Message})"); return null; }
        }

        var preferredSize = Field("PreferredResolution", () => target.PreferredResolution);

        return new TargetSnapshot(
            reference,
            EdidManufacturerCode: Text("EDIDManufactureCode", () => target.EDIDManufactureCode),
            EdidProductCode: Field("EDIDProductCode", () => target.EDIDProductCode),
            FriendlyName: Text("FriendlyName", () => target.FriendlyName),
            IsAvailable: Field("IsAvailable", () => target.IsAvailable),
            ConnectorInstance: Field("ConnectorInstance", () => target.ConnectorInstance),
            PreferredWidth: preferredSize?.Width,
            PreferredHeight: preferredSize?.Height,
            PreferredRefreshRateHz: Field("PreferredSignalMode",
                () => target.PreferredSignalMode.VerticalSyncFrequencyInMillihertz / 1000.0),
            ReadErrors: errors);
    }

    private static string? Read(Func<string> read)
    {
        try { return read(); }
        catch (Exception) { return null; }
    }
}
