using WindowsDisplayAPI.DisplayConfig;

namespace DisplayScenes.Core.Display;

/// <summary>
/// Primitives bas niveau sur la topologie d'écrans via l'API CCD de Windows (WindowsDisplayAPI, un
/// wrapper de QueryDisplayConfig/SetDisplayConfig). La résolution d'une scène déclarative en
/// topologie concrète (quel écran du registre correspond à quelle cible vivante, primaire par
/// défaut, écran manquant...) est dans SceneResolver, pas ici : cette classe ne fait qu'énumérer
/// et appliquer.
/// </summary>
public static class DisplayEngine
{
    /// <summary>Liste le catalogue des écrans connus de Windows (allumés ou non), dédupliqués par cible.
    /// Diagnostic uniquement : ne sert pas à résoudre une scène (cf. SceneResolver + DisplayRegistry).</summary>
    public static IReadOnlyList<ConnectedDisplay> ListKnownDisplays()
    {
        var activePaths = PathInfo.GetActivePaths()
            .Where(p => p.TargetsInfo.Length > 0)
            .Select(p => (Name: TargetName(p), p.IsGDIPrimary, p.Resolution, Hz: p.TargetsInfo[0].SignalInfo.VerticalSyncFrequencyInMillihertz / 1000.0))
            .ToList();

        var catalog = PathDisplayTarget.GetDisplayTargets().DistinctBy(t => (t.Adapter, t.TargetId));

        return catalog
            .Select(t =>
            {
                var name = SafeFriendlyName(t);
                var active = activePaths.FirstOrDefault(a => a.Name == name);
                return new ConnectedDisplay(name, active.Name is not null, active.IsGDIPrimary, t.IsAvailable,
                    active.Name is not null ? active.Resolution : null, active.Name is not null ? active.Hz : null);
            })
            .ToList();
    }

    internal static string TargetName(PathInfo p) =>
        p.TargetsInfo.Length > 0 ? SafeFriendlyName(p.TargetsInfo[0].DisplayTarget) : "(sans cible)";

    /// <summary>FriendlyName lève pour certaines cibles sans info EDID disponible (ex. sorties
    /// virtuelles). On les nomme plutôt que de faire planter toute l'énumération.</summary>
    internal static string SafeFriendlyName(PathDisplayTarget target)
    {
        try { return target.FriendlyName; }
        catch (Exception) { return $"(sans nom, cible #{target.TargetId})"; }
    }
}

public sealed class DisplaySceneException : Exception
{
    public DisplaySceneException(string message) : base(message) { }
}
