namespace DisplayScenes.Core.Layout;

/// <summary>Ce qu'est une disposition d'écrans valide. Une seule définition, utilisée partout :
/// aucun écran n'en recouvre un autre, et tous forment un seul bloc relié par des bords communs.
/// Windows refuse les trous et les recouvrements ; il réarrange alors « de manière non définie »
/// (documentation Microsoft, « Desktop Layout »), d'où l'obligation de ne lui envoyer que des
/// dispositions valides.</summary>
public static class LayoutRules
{
    /// <summary>Longueur minimale de bord que deux écrans doivent partager pour être considérés
    /// comme attachés. Un simple contact par le coin n'est donc pas un contact : il n'est ni
    /// exigé ni interdit, il ne compte pas.</summary>
    public const int MinSharedEdge = 100;

    /// <summary>Longueur de bord commun exigée entre deux côtés qui se font face. C'est
    /// <see cref="MinSharedEdge"/>, ramené au côté le plus court quand un écran est plus petit
    /// que ce minimum (il doit alors partager tout son côté) : un contact valide existe ainsi
    /// toujours, quelles que soient les tailles.</summary>
    public static int RequiredContact(int sideA, int sideB) =>
        Math.Min(MinSharedEdge, Math.Min(sideA, sideB));

    /// <summary>Vrai si les deux écrans se recouvrent. Un bord ou un coin commun n'est pas un
    /// recouvrement.</summary>
    public static bool Overlap(ScreenRect a, ScreenRect b) =>
        Math.Min(a.Right, b.Right) > Math.Max(a.X, b.X) &&
        Math.Min(a.Bottom, b.Bottom) > Math.Max(a.Y, b.Y);

    /// <summary>Vrai si les deux écrans partagent un bord sur une longueur suffisante.</summary>
    public static bool Attached(ScreenRect a, ScreenRect b)
    {
        if (a.Right == b.X || b.Right == a.X)
        {
            var shared = Math.Min(a.Bottom, b.Bottom) - Math.Max(a.Y, b.Y);
            if (shared >= RequiredContact(a.Height, b.Height)) return true;
        }

        if (a.Bottom == b.Y || b.Bottom == a.Y)
        {
            var shared = Math.Min(a.Right, b.Right) - Math.Max(a.X, b.X);
            if (shared >= RequiredContact(a.Width, b.Width)) return true;
        }

        return false;
    }

    /// <summary>Vrai si la disposition est valide : aucun recouvrement, un seul bloc.</summary>
    public static bool IsValid(IReadOnlyList<ScreenRect> screens)
    {
        for (var i = 0; i < screens.Count; i++)
            for (var j = i + 1; j < screens.Count; j++)
                if (Overlap(screens[i], screens[j])) return false;

        return IsSingleBlock(screens);
    }

    private static bool IsSingleBlock(IReadOnlyList<ScreenRect> screens)
    {
        if (screens.Count <= 1) return true;

        var reached = new bool[screens.Count];
        var pending = new Stack<int>();
        reached[0] = true;
        pending.Push(0);
        var reachedCount = 1;

        while (pending.Count > 0)
        {
            var current = pending.Pop();
            for (var other = 0; other < screens.Count; other++)
            {
                if (reached[other] || !Attached(screens[current], screens[other])) continue;
                reached[other] = true;
                reachedCount++;
                pending.Push(other);
            }
        }

        return reachedCount == screens.Count;
    }
}
