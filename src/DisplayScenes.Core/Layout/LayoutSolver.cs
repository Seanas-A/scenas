namespace DisplayScenes.Core.Layout;

/// <summary>Transforme n'importe quelle disposition d'écrans en la disposition valide la plus
/// naturelle, autour d'un écran d'ancrage qui ne bouge pas (celui qu'on vient de lâcher dans
/// l'éditeur, ou l'écran principal quand on répare une disposition). Une seule règle :
/// <list type="number">
/// <item>les écrans qui tenaient ensemble forment des groupes qui bougent d'un seul tenant ;</item>
/// <item>tant qu'il reste plusieurs groupes, on réunit les deux qui demandent le plus petit
/// déplacement, en commençant par ceux qui se recouvrent.</item>
/// </list>
/// Le déplacement est toujours celui de <see cref="ContactGeometry.NearestContactTranslation"/> :
/// écarter un écran lâché sur un autre et rapprocher un écran lâché à l'écart sont le même geste.
/// </summary>
public static class LayoutSolver
{
    /// <summary>Renvoie les mêmes écrans, dans le même ordre, à des positions formant une
    /// disposition valide (<see cref="LayoutRules.IsValid"/>). L'écran <paramref name="anchorId"/>
    /// ne bouge pas. Une disposition déjà valide est renvoyée inchangée.</summary>
    public static IReadOnlyList<ScreenRect> Settle(IReadOnlyList<ScreenRect> screens, string anchorId)
    {
        Validate(screens, anchorId);

        // Ordre de travail fixe, pour que le résultat ne dépende pas de l'ordre reçu.
        var ordered = screens.OrderBy(s => s.Id, StringComparer.Ordinal).ToList();
        var anchor = ordered.First(s => s.Id == anchorId);
        var metric = new Metric(anchor.Width, anchor.Height);

        var groups = RigidGroups(ordered, anchor, metric);

        while (groups.Count > 1)
        {
            var move = NextMove(groups, metric);
            move.Fixed.Absorb(move.Mobile, move.Offset);
            groups.Remove(move.Mobile);
        }

        var settled = groups[0].Screens.ToDictionary(s => s.Id);
        return screens.Select(s => settled[s.Id]).ToArray();
    }

    /// <summary>Ce que devient la disposition <paramref name="before"/> si l'écran tenu est lâché
    /// à la position <paramref name="held"/>. Le résultat est présenté du point de vue de ceux
    /// qui n'ont pas bougé : parmi les autres écrans, le plus grand nombre garde exactement sa
    /// place, et c'est l'écran lâché (avec, s'il y a lieu, ceux qu'il pousse) qu'on voit se
    /// déplacer. Seules les positions relatives comptent ; ce choix ne change que l'affichage.</summary>
    public static IReadOnlyList<ScreenRect> Drop(IReadOnlyList<ScreenRect> before, ScreenRect held)
    {
        var settled = Settle(before.Select(s => s.Id == held.Id ? held : s).ToArray(), held.Id);

        var shift = before
            .Select((screen, index) => (screen, index))
            .Where(x => x.screen.Id != held.Id)
            .Select(x => new Offset(x.screen.X - settled[x.index].X, x.screen.Y - settled[x.index].Y))
            .GroupBy(offset => offset)
            .OrderByDescending(sameShift => sameShift.Count())
            .Select(sameShift => sameShift.Key)
            .FirstOrDefault(Offset.Zero);

        return settled.Select(s => s.Translate(shift)).ToArray();
    }

    /// <summary>Place des écrans en plus autour d'une disposition qui, elle, ne bouge pas : chacun
    /// est collé au reste, au plus près de la position qu'il avait, sans rien recouvrir. Sert à
    /// montrer les écrans éteints d'une scène à côté de ses écrans allumés.</summary>
    public static IReadOnlyList<ScreenRect> Attach(IReadOnlyList<ScreenRect> layout, IReadOnlyList<ScreenRect> extras, string anchorId)
    {
        var anchor = layout.First(s => s.Id == anchorId);
        var metric = new Metric(anchor.Width, anchor.Height);
        var block = layout.ToList();

        // Ordre de travail fixe, pour que le résultat ne dépende pas de l'ordre reçu.
        foreach (var extra in extras.OrderBy(s => s.Id, StringComparer.Ordinal))
            block.Add(extra.Translate(ContactGeometry.NearestContactTranslation(new[] { extra }, block, metric)));

        var placed = block.Skip(layout.Count).ToDictionary(s => s.Id);
        return extras.Select(s => placed[s.Id]).ToArray();
    }

    /// <summary>Déplace toute la disposition pour mettre l'écran <paramref name="originId"/> en
    /// (0, 0) : c'est la convention de Windows pour l'écran principal. La forme ne change pas.</summary>
    public static IReadOnlyList<ScreenRect> Normalize(IReadOnlyList<ScreenRect> screens, string originId)
    {
        var origin = screens.First(s => s.Id == originId);
        var shift = new Offset(-origin.X, -origin.Y);
        return screens.Select(s => s.Translate(shift)).ToArray();
    }

    /// <summary>Les groupes de départ : l'ancre seule, puis les autres écrans regroupés par bords
    /// communs. Une jonction entre deux écrans ne compte plus quand l'ancre, posée à cheval dessus,
    /// pousse ses deux côtés dans des directions opposées : c'est ce qui permet aux voisins de
    /// s'écarter pour lui faire de la place, alors qu'un groupe poussé d'un seul côté reste entier.</summary>
    private static List<Group> RigidGroups(List<ScreenRect> ordered, ScreenRect anchor, Metric metric)
    {
        var others = ordered.Where(s => s.Id != anchor.Id).ToList();
        var groupOf = Enumerable.Range(0, others.Count).ToArray();

        int Find(int index)
        {
            while (groupOf[index] != index) index = groupOf[index] = groupOf[groupOf[index]];
            return index;
        }

        var pushes = others
            .Select(s => LayoutRules.Overlap(s, anchor)
                ? ContactGeometry.NearestContactTranslation(new[] { s }, new[] { anchor }, metric)
                : (Offset?)null)
            .ToArray();

        for (var i = 0; i < others.Count; i++)
        {
            for (var j = i + 1; j < others.Count; j++)
            {
                if (!LayoutRules.Attached(others[i], others[j])) continue;
                if (pushes[i] is { } a && pushes[j] is { } b && (long)a.X * b.X + (long)a.Y * b.Y < 0) continue;
                groupOf[Find(j)] = Find(i);
            }
        }

        var groups = new List<Group> { new(new List<ScreenRect> { anchor }, hasAnchor: true) };
        foreach (var members in others.Select((screen, index) => (screen, root: Find(index))).GroupBy(x => x.root))
        {
            var group = members.Select(x => x.screen).ToList();
            if (OverlapsItself(group))
                groups.AddRange(group.Select(s => new Group(new List<ScreenRect> { s }, hasAnchor: false)));
            else
                groups.Add(new Group(group, hasAnchor: false));
        }

        return groups;
    }

    /// <summary>La prochaine réunion : parmi toutes les paires de groupes, celle qui demande le
    /// plus petit déplacement, les paires qui se recouvrent passant avant les autres.</summary>
    private static Move NextMove(List<Group> groups, Metric metric)
    {
        Move? best = null;

        for (var i = 0; i < groups.Count; i++)
        {
            for (var j = i + 1; j < groups.Count; j++)
            {
                var (fixedGroup, mobile) = Roles(groups[i], groups[j]);
                var candidate = new Move(
                    fixedGroup, mobile,
                    ContactGeometry.NearestContactTranslation(mobile.Screens, fixedGroup.Screens, metric),
                    Overlapping: fixedGroup.Overlaps(mobile));

                if (best is null || IsBefore(candidate, best.Value, metric)) best = candidate;
            }
        }

        return best!.Value;
    }

    /// <summary>Lequel des deux groupes se déplace : jamais celui de l'ancre ; sinon le plus petit
    /// rejoint le plus grand ; à taille égale, un ordre fixe décide.</summary>
    private static (Group Fixed, Group Mobile) Roles(Group a, Group b)
    {
        if (a.HasAnchor) return (a, b);
        if (b.HasAnchor) return (b, a);
        if (a.Screens.Count != b.Screens.Count) return a.Screens.Count > b.Screens.Count ? (a, b) : (b, a);
        return string.CompareOrdinal(a.Key, b.Key) < 0 ? (a, b) : (b, a);
    }

    private static bool IsBefore(Move a, Move b, Metric metric)
    {
        if (a.Overlapping != b.Overlapping) return a.Overlapping;

        var byLength = metric.Compare(a.Offset, b.Offset);
        if (byLength != 0) return byLength < 0;

        var byFixed = string.CompareOrdinal(a.Fixed.Key, b.Fixed.Key);
        return byFixed != 0 ? byFixed < 0 : string.CompareOrdinal(a.Mobile.Key, b.Mobile.Key) < 0;
    }

    private static bool OverlapsItself(List<ScreenRect> group)
    {
        for (var i = 0; i < group.Count; i++)
            for (var j = i + 1; j < group.Count; j++)
                if (LayoutRules.Overlap(group[i], group[j])) return true;
        return false;
    }

    private static void Validate(IReadOnlyList<ScreenRect> screens, string anchorId)
    {
        if (screens.Any(s => s.Width <= 0 || s.Height <= 0))
            throw new ArgumentException("Un écran a une largeur ou une hauteur nulle ou négative.", nameof(screens));
        if (screens.Select(s => s.Id).Distinct(StringComparer.Ordinal).Count() != screens.Count)
            throw new ArgumentException("Deux écrans portent le même identifiant.", nameof(screens));
        if (screens.All(s => s.Id != anchorId))
            throw new ArgumentException($"L'écran d'ancrage « {anchorId} » n'est pas dans la disposition.", nameof(anchorId));
    }

    private readonly record struct Move(Group Fixed, Group Mobile, Offset Offset, bool Overlapping);

    /// <summary>Des écrans qui bougent d'un seul tenant.</summary>
    private sealed class Group
    {
        public Group(List<ScreenRect> screens, bool hasAnchor)
        {
            Screens = screens;
            HasAnchor = hasAnchor;
            Key = screens.Select(s => s.Id).Min(StringComparer.Ordinal)!;
        }

        public List<ScreenRect> Screens { get; }
        public bool HasAnchor { get; }

        /// <summary>Identité stable du groupe (son plus petit identifiant d'écran), pour départager.</summary>
        public string Key { get; private set; }

        public bool Overlaps(Group other) =>
            Screens.Any(mine => other.Screens.Any(theirs => LayoutRules.Overlap(mine, theirs)));

        /// <summary>Déplace <paramref name="other"/> puis l'intègre à ce groupe.</summary>
        public void Absorb(Group other, Offset offset)
        {
            Screens.AddRange(other.Screens.Select(s => s.Translate(offset)));
            if (string.CompareOrdinal(other.Key, Key) < 0) Key = other.Key;
        }
    }
}
