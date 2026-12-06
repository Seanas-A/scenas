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

    /// <summary>Le signal "préféré" que rapporte l'EDID n'est pas toujours le meilleur : certains
    /// téléviseurs annoncent 3840x2160 à 30 Hz comme préféré alors qu'ils gèrent très bien le
    /// 60 Hz. En dessous de 50 Hz à sa résolution préférée, on demande 60 Hz explicitement plutôt
    /// que de suivre l'EDID les yeux fermés. Interne : réutilisé par
    /// SceneResolver quand une scène ne précise pas de fréquence pour un écran qui s'allume.</summary>
    internal static PathTargetSignalInfo BestSignalMode(PathDisplayTarget target)
    {
        var preferred = target.PreferredSignalMode;
        if (preferred.VerticalSyncFrequencyInMillihertz >= 50_000) return preferred;

        var res = target.PreferredResolution;
        return new PathTargetSignalInfo(res, res, 60_000UL, preferred.ScanLineOrdering);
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
