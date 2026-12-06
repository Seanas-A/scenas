using System.Drawing;
using DisplayScenes.Core.Display;
using DisplayScenes.Core.DisplayRegistry;
using DisplayScenes.Core.Models;
using WindowsDisplayAPI.DisplayConfig;
using WindowsDisplayAPI.Native.DisplayConfig;

namespace DisplayScenes.Core;

/// <summary>
/// Traduit une scène déclarative (références au registre d'écrans) en topologie Windows concrète,
/// et l'applique ou la valide. Règles :
///   - un écran déclaré mais non détecté dans le scan courant est ignoré, pas une erreur : la
///     scène s'applique quand même pour le reste (annoncé, jamais silencieux) ;
///   - aucun écran déclaré ne se résout -> refus (garde-fou, ne jamais tout éteindre) ;
///   - pas de principal valide déclaré -> le premier écran résolu est choisi, annoncé ;
///   - un écran déjà actif n'est jamais repositionné ni reconstruit (position/résolution/fréquence
///     réelles préservées) ; un écran qui s'allume prend la position déclarée dans la scène, et sa
///     résolution/fréquence déclarées ou, à défaut, celles qu'« automatique » désigne
///     (voir ModeCatalog) ;
///   - le primaire doit être en (0,0) : translation en bloc de tout le groupe si besoin, ce qui
///     préserve les positions relatives au lieu de les recalculer.
/// </summary>
public static class SceneResolver
{
    public sealed record ResolvedTopology(List<PathInfo> Paths, List<string> Notices, HashSet<string> SkippedEntryIds);

    public static ResolvedTopology Resolve(Scene scene, DisplayRegistryScanner.ScanResult scan)
    {
        var liveTargetsByEntryId = scan.LiveTargetsByEntryId;
        var notices = new List<string>();
        var skipped = new HashSet<string>();
        var activePaths = PathInfo.GetActivePaths();

        var resolved = new List<(PathInfo? Existing, PathDisplayTarget Target, DisplayPlacement Placement)>();
        foreach (var placement in scene.Displays.Where(d => d.On))
        {
            if (!liveTargetsByEntryId.TryGetValue(placement.DisplayRegistryEntryId, out var target))
            {
                skipped.Add(placement.DisplayRegistryEntryId);
                notices.Add($"Écran '{placement.DisplayRegistryEntryId}' non détecté : ignoré, scène appliquée partiellement.");
                continue;
            }

            var existing = activePaths.FirstOrDefault(p => p.TargetsInfo.Any(t => IsSameTarget(t.DisplayTarget, target)));
            resolved.Add((existing, target, placement));
        }

        if (resolved.Count == 0)
            throw new DisplaySceneException("La scène n'allume aucun écran détecté : refus (garde-fou).");

        var usedSourceIds = activePaths.Select(p => (p.DisplaySource.Adapter, p.DisplaySource.SourceId)).ToList();
        uint NextFreeSourceId(PathDisplayAdapter adapter)
        {
            uint id = 0;
            while (usedSourceIds.Any(u => u.Adapter.Equals(adapter) && u.SourceId == id)) id++;
            usedSourceIds.Add((adapter, id));
            return id;
        }

        var placed = new List<PathInfo>();
        foreach (var (existing, target, placement) in resolved)
        {
            if (existing is not null)
            {
                placed.Add(existing);
                continue;
            }

            var entry = scan.Registry.First(e => e.Id == placement.DisplayRegistryEntryId);
            var mode = ModeCatalog.From(entry.KnownModes, entry.PreferredMode)
                           .Resolve(placement.ResolutionWidth, placement.ResolutionHeight, placement.RefreshRateHz)
                       ?? throw new DisplaySceneException($"Écran '{entry.DisplayLabel}' : aucun mode d'affichage connu.");

            var resolution = new Size(mode.Width, mode.Height);
            var position = new Point(placement.PositionX, placement.PositionY);
            // Le mode préféré de l'écran est demandé avec ses réglages exacts, tels qu'il les
            // annonce ; tout autre mode est décrit par sa taille et sa fréquence, et Windows
            // complète le reste.
            var signal = mode == entry.PreferredMode
                ? target.PreferredSignalMode
                : new PathTargetSignalInfo(resolution, resolution, (ulong)mode.RefreshRateHz * 1000UL, target.PreferredSignalMode.ScanLineOrdering);

            var source = new PathDisplaySource(target.Adapter, NextFreeSourceId(target.Adapter));
            var targetInfo = new PathTargetInfo(target, signal, DisplayConfigRotation.Identity, DisplayConfigScaling.Identity);
            placed.Add(new PathInfo(source, position, resolution, DisplayConfigPixelFormat.PixelFormat32Bpp, new[] { targetInfo }));
        }

        var primaryResolved = resolved.FirstOrDefault(r =>
            r.Placement.Primary && !skipped.Contains(r.Placement.DisplayRegistryEntryId));
        if (primaryResolved == default)
        {
            primaryResolved = resolved.First(r => !skipped.Contains(r.Placement.DisplayRegistryEntryId));
            notices.Add($"Aucun écran principal valide déclaré : '{primaryResolved.Placement.DisplayRegistryEntryId}' choisi automatiquement.");
        }

        var primaryPath = placed.First(p => p.TargetsInfo.Any(t => IsSameTarget(t.DisplayTarget, primaryResolved.Target)));
        if (primaryPath.Position != new Point(0, 0))
        {
            var (dx, dy) = (-primaryPath.Position.X, -primaryPath.Position.Y);
            placed = placed
                .Select(p => new PathInfo(p.DisplaySource, new Point(p.Position.X + dx, p.Position.Y + dy), p.Resolution, p.PixelFormat, p.TargetsInfo))
                .ToList();
        }

        return new ResolvedTopology(placed, notices, skipped);
    }

    /// <summary>Valide la topologie résolue SANS la toucher (SDC_VALIDATE sous-jacent). Permet de
    /// vérifier qu'une scène est réalisable sans y être physiquement, ni risquer l'écran.</summary>
    public static bool Validate(Scene scene, DisplayRegistryScanner.ScanResult scan, out List<string> notices)
    {
        var resolvedTopology = Resolve(scene, scan);
        notices = resolvedTopology.Notices;
        return PathInfo.ValidatePathInfos(resolvedTopology.Paths, allowChanges: true);
    }

    public static List<string> Apply(Scene scene, DisplayRegistryScanner.ScanResult scan)
    {
        var resolvedTopology = Resolve(scene, scan);
        // saveToDatabase : écrit la config dans la base persistante de Windows (par jeu d'écrans
        // exact, via leur EDID), pour qu'elle survive à un redémarrage. forceModeEnumeration :
        // laisse Windows valider/compléter les timings exacts plutôt que d'exiger que nos signaux
        // construits à la main soient déjà parfaits.
        PathInfo.ApplyPathInfos(resolvedTopology.Paths, allowChanges: true, saveToDatabase: true, forceModeEnumeration: true);
        return resolvedTopology.Notices;
    }

    /// <summary>Identifiants du registre actuellement allumés, déduits du scan courant. Utilisé par
    /// SceneEngine pour détecter la scène active et évaluer le risque sans dupliquer cette jointure.</summary>
    public static HashSet<string> GetActiveEntryIds(Dictionary<string, PathDisplayTarget> liveTargetsByEntryId)
    {
        var activeTargets = PathInfo.GetActivePaths()
            .SelectMany(p => p.TargetsInfo)
            .Select(t => t.DisplayTarget)
            .ToList();

        return liveTargetsByEntryId
            .Where(kv => activeTargets.Any(t => IsSameTarget(t, kv.Value)))
            .Select(kv => kv.Key)
            .ToHashSet();
    }

    public static string? GetActivePrimaryEntryId(Dictionary<string, PathDisplayTarget> liveTargetsByEntryId)
    {
        var primaryTarget = PathInfo.GetActivePaths().FirstOrDefault(p => p.IsGDIPrimary)?.TargetsInfo.FirstOrDefault()?.DisplayTarget;
        if (primaryTarget is null) return null;
        return liveTargetsByEntryId.FirstOrDefault(kv => IsSameTarget(kv.Value, primaryTarget)).Key;
    }

    private static bool IsSameTarget(PathDisplayTarget a, PathDisplayTarget b) =>
        a.Adapter.Equals(b.Adapter) && a.TargetId == b.TargetId;
}
