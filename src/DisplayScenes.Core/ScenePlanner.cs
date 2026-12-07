using DisplayScenes.Core.Display;
using DisplayScenes.Core.DisplayRegistry;
using DisplayScenes.Core.Layout;
using DisplayScenes.Core.Models;

namespace DisplayScenes.Core;

/// <summary>Un écran tel que la scène le veut : sa place dans le bureau, son mode, et s'il est
/// l'écran principal.</summary>
public sealed record PlannedScreen(string EntryId, int X, int Y, DisplayMode Mode, bool IsPrimary)
{
    /// <summary>Vrai si ces réglages sont ceux du mode voulu. Windows annonce 59,94 Hz là où ses
    /// listes disent 59 ou 60 : à moins d'un hertz près, c'est la même fréquence.</summary>
    public bool IsMode(int width, int height, double refreshRateHz) =>
        (width, height) == (Mode.Width, Mode.Height) && Math.Abs(refreshRateHz - Mode.RefreshRateHz) < 1;

    /// <summary>Vrai si l'écran est déjà allumé dans ce mode.</summary>
    public bool HasModeOf(DisplayStatus status) =>
        status is { IsActiveNow: true, CurrentResolutionWidth: { } width, CurrentResolutionHeight: { } height, CurrentRefreshRateHz: { } hz }
        && IsMode(width, height, hz);

    public bool IsInPlace(DisplayStatus status) =>
        HasModeOf(status)
        && (status.CurrentPositionX, status.CurrentPositionY) == (X, Y)
        && status.IsPrimaryNow == IsPrimary;
}

/// <summary>Ce que le moteur demande à Windows pour une scène : les écrans à allumer, tous les
/// autres étant éteints. <see cref="Notices"/> dit ce qui a dû être décidé à la place de la scène
/// (écran absent, écran principal non désigné).</summary>
public sealed record ScenePlan(IReadOnlyList<PlannedScreen> Screens, IReadOnlyList<string> Notices)
{
    /// <summary>Vrai si l'état réel est déjà exactement celui du plan : mêmes écrans allumés, aux
    /// mêmes places, dans les mêmes modes, avec le même écran principal.</summary>
    public bool IsInPlace(IReadOnlyList<DisplayStatus> statuses)
    {
        var lit = statuses.Where(s => s.IsActiveNow).ToDictionary(s => s.Entry.Id);
        return lit.Count == Screens.Count
               && Screens.All(screen => lit.TryGetValue(screen.EntryId, out var status) && screen.IsInPlace(status));
    }

    /// <summary>Les écrans que la bascule allume, éteint ou change de mode. Un écran qui ne fait
    /// que changer de place n'en fait pas partie : son image ne s'interrompt pas.</summary>
    public IReadOnlySet<string> ChangedEntryIds(IReadOnlyList<DisplayStatus> statuses)
    {
        var kept = Screens
            .Where(screen => statuses.Any(status => status.Entry.Id == screen.EntryId && screen.HasModeOf(status)))
            .Select(screen => screen.EntryId)
            .ToHashSet();

        return statuses.Where(status => status.IsActiveNow).Select(status => status.Entry.Id)
            .Concat(Screens.Select(screen => screen.EntryId))
            .Where(id => !kept.Contains(id))
            .ToHashSet();
    }

    /// <summary>Vrai si la bascule peut laisser sans image : soit aucun écran ne reste allumé tel
    /// quel, soit elle change un écran marqué « à risque » dans le registre. C'est ce qui arme le
    /// filet de sécurité (retour automatique faute de confirmation).</summary>
    public bool IsRisky(IReadOnlyList<DisplayStatus> statuses)
    {
        var changed = ChangedEntryIds(statuses);
        return Screens.All(screen => changed.Contains(screen.EntryId))
               || statuses.Any(status => status.Entry.IsRisky && changed.Contains(status.Entry.Id));
    }
}

/// <summary>
/// Traduit une scène en plan pour Windows, sans rien lire ni rien appliquer. La scène impose la
/// place et le mode de chaque écran, qu'il soit déjà allumé ou non. Règles :
///   - un écran de la scène qui n'est pas branché est laissé de côté, et c'est annoncé ;
///   - si aucun écran de la scène n'est branché, refus : on n'éteint jamais tout ;
///   - sans écran principal désigné (ou s'il est absent), le premier écran présent le devient,
///     et c'est annoncé ;
///   - les places passent toujours par <see cref="LayoutSolver"/> : ce qui part vers Windows est
///     une disposition valide, écran principal en (0, 0), même si la scène a été écrite pour
///     d'autres écrans ou d'autres tailles. Une disposition déjà valide n'est pas modifiée.
/// </summary>
public static class ScenePlanner
{
    public static ScenePlan Plan(Scene scene, IReadOnlyList<DisplayStatus> statuses)
    {
        var notices = new List<string>();
        var present = new List<(DisplayPlacement Placement, DisplayStatus Status)>();

        foreach (var placement in scene.Displays.Where(d => d.On))
        {
            var status = statuses.FirstOrDefault(s => s.Entry.Id == placement.DisplayRegistryEntryId);
            if (status is { IsConnectedNow: true })
                present.Add((placement, status));
            else
                notices.Add($"Écran « {status?.Entry.DisplayLabel ?? placement.DisplayRegistryEntryId} » non détecté : laissé de côté.");
        }

        if (present.Count == 0)
            throw new DisplaySceneException("La scène n'allume aucun écran détecté : refus, pour ne pas tout éteindre.");

        var primary = present.FirstOrDefault(p => p.Placement.Primary);
        if (primary == default)
        {
            primary = present[0];
            notices.Add($"Aucun écran principal présent dans la scène : « {primary.Status.Entry.DisplayLabel} » le devient.");
        }
        var primaryId = primary.Placement.DisplayRegistryEntryId;

        var modes = present.ToDictionary(
            p => p.Placement.DisplayRegistryEntryId,
            p => SceneLayout.ModeOf(p.Placement, p.Status)
                 ?? throw new DisplaySceneException($"Écran « {p.Status.Entry.DisplayLabel} » : aucun mode d'affichage connu."));

        var wanted = present
            .Select(p => new ScreenRect(p.Placement.DisplayRegistryEntryId, p.Placement.PositionX, p.Placement.PositionY,
                modes[p.Placement.DisplayRegistryEntryId].Width, modes[p.Placement.DisplayRegistryEntryId].Height))
            .ToArray();
        var layout = LayoutSolver.Normalize(LayoutSolver.Settle(wanted, primaryId), primaryId);

        return new ScenePlan(
            layout.Select(rect => new PlannedScreen(rect.Id, rect.X, rect.Y, modes[rect.Id], rect.Id == primaryId)).ToList(),
            notices);
    }
}
