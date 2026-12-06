using System.Drawing;
using System.Text.Json;
using System.Text.RegularExpressions;
using DisplayScenes.Core.DisplayRegistry;
using DisplayScenes.Core.Models;
using WindowsDisplayAPI.DisplayConfig;

namespace DisplayScenes.Core.Storage;

/// <summary>Convertit un scenes.json v1 (écrans résolus par motif de nom EDID, position gauche/
/// droite fixe) vers le schéma v2 (écrans résolus par le registre, position libre en pixels).
/// Usage unique, au premier chargement suivant la mise à jour : une fois converti, scenes.json
/// est écrit au nouveau format et ce chemin de code n'est plus pris pour cette installation.</summary>
internal static class SceneMigration
{
    public static bool IsLegacyFormat(string json)
    {
        using var doc = JsonDocument.Parse(json);
        if (!doc.RootElement.TryGetProperty("Scenes", out var scenes) || scenes.GetArrayLength() == 0)
            return false;
        return scenes[0].TryGetProperty("Monitors", out _);
    }

    public static (List<Scene> Scenes, List<DisplayRegistryEntry> Registry, List<string> Notices) Migrate(string json, List<DisplayRegistryEntry> currentRegistry)
    {
        var notices = new List<string>();
        var legacy = JsonSerializer.Deserialize<LegacySceneFile>(json) ?? new LegacySceneFile();

        var scan = DisplayRegistryScanner.Scan(currentRegistry);
        var registry = scan.Registry;
        notices.AddRange(scan.Notices);

        // Position canonique par écran du registre : celle réellement active maintenant pour les
        // écrans actifs, ou calculée une fois (vieil algorithme gauche/droite/bas-aligné v1) pour
        // un écran jamais actif pendant la migration (ex. la TV, éteinte au moment de migrer).
        var activePaths = PathInfo.GetActivePaths().Where(p => p.TargetsInfo.Length > 0).ToList();
        var canonicalPosition = new Dictionary<string, Point>();
        var canonicalSize = new Dictionary<string, Size>();
        foreach (var (entryId, target) in scan.LiveTargetsByEntryId)
        {
            var active = activePaths.FirstOrDefault(p => p.TargetsInfo.Any(t =>
                t.DisplayTarget.Adapter.Equals(target.Adapter) && t.DisplayTarget.TargetId == target.TargetId));
            if (active is not null)
            {
                canonicalPosition[entryId] = active.Position;
                canonicalSize[entryId] = active.Resolution;
            }
        }

        // Écrans jamais actifs pendant la migration (ex. la TV, éteinte) : position déduite une
        // fois, en rejouant l'ancien algorithme gauche/droite/bas-aligné contre le groupe déjà
        // positionné (identique à ce que l'ancien moteur aurait calculé en l'allumant depuis Bureau).
        foreach (var legacyScene in legacy.Scenes)
        {
            foreach (var rule in legacyScene.Monitors.Where(r => r.Side != "None"))
            {
                var entryId = ResolveEntryId(rule.NamePattern, registry, scan.LiveTargetsByEntryId);
                if (entryId is null || canonicalPosition.ContainsKey(entryId)) continue;
                if (!scan.LiveTargetsByEntryId.TryGetValue(entryId, out var target)) continue;

                var minX = canonicalPosition.Count > 0 ? canonicalPosition.Values.Min(p => p.X) : 0;
                var maxX = canonicalPosition.Count > 0
                    ? canonicalPosition.Select(kv => kv.Value.X + canonicalSize[kv.Key].Width).Max()
                    : 0;
                var bottom = canonicalPosition.Count > 0
                    ? canonicalPosition.Select(kv => kv.Value.Y + canonicalSize[kv.Key].Height).Max()
                    : target.PreferredResolution.Height;

                var x = rule.Side == "Left" ? minX - target.PreferredResolution.Width : maxX;
                var y = bottom - target.PreferredResolution.Height;
                canonicalPosition[entryId] = new Point(x, y);
                canonicalSize[entryId] = target.PreferredResolution;
                notices.Add($"Position de '{target.FriendlyName}' déduite de l'ancienne disposition (côté {rule.Side}), à vérifier dans l'éditeur.");
            }
        }

        var migratedScenes = legacy.Scenes.Select(legacyScene => new Scene
        {
            Id = legacyScene.Id,
            Name = legacyScene.Name,
            ColorHex = legacyScene.ColorHex,
            IconGlyph = legacyScene.IconGlyph,
            Hotkey = legacyScene.Hotkey,
            AudioNamePattern = legacyScene.AudioNamePattern,
            Displays = legacyScene.Monitors
                .Select(rule =>
                {
                    var entryId = ResolveEntryId(rule.NamePattern, registry, scan.LiveTargetsByEntryId);
                    if (entryId is null)
                    {
                        notices.Add($"Scène '{legacyScene.Name}' : motif '{rule.NamePattern}' non résolu, règle ignorée.");
                        return null;
                    }
                    var position = canonicalPosition.GetValueOrDefault(entryId, new Point(0, 0));
                    return new DisplayPlacement
                    {
                        DisplayRegistryEntryId = entryId,
                        On = rule.On,
                        Primary = rule.Primary,
                        PositionX = position.X,
                        PositionY = position.Y,
                    };
                })
                .Where(d => d is not null)
                .Select(d => d!)
                .ToList(),
        }).ToList();

        return (migratedScenes, registry, notices);
    }

    private static string? ResolveEntryId(string namePattern, List<DisplayRegistryEntry> registry, Dictionary<string, PathDisplayTarget> liveTargets)
    {
        var regex = "^" + Regex.Escape(namePattern).Replace("\\*", ".*").Replace("\\?", ".") + "$";
        var match = registry.FirstOrDefault(e => Regex.IsMatch(e.EdidFriendlyName, regex, RegexOptions.IgnoreCase));
        return match?.Id;
    }

    private sealed class LegacyMonitorRule
    {
        public string NamePattern { get; set; } = "";
        public bool On { get; set; }
        public bool Primary { get; set; }
        public string Side { get; set; } = "None";
    }

    private sealed class LegacyScene
    {
        public string Id { get; set; } = "";
        public string Name { get; set; } = "";
        public string ColorHex { get; set; } = "";
        public string IconGlyph { get; set; } = "";
        public string Hotkey { get; set; } = "";
        public string AudioNamePattern { get; set; } = "";
        public List<LegacyMonitorRule> Monitors { get; set; } = new();
    }

    private sealed class LegacySceneFile
    {
        public List<LegacyScene> Scenes { get; set; } = new();
    }
}
