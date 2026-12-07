using CsCheck;
using Scenas.Core;
using Scenas.Core.Audio;
using Scenas.Core.Display;
using Scenas.Core.DisplayRegistry;
using Scenas.Core.Layout;
using Scenas.Core.Models;
using Scenas.Core.Platform;
using Scenas.Tests.Platform;

namespace Scenas.Tests;

/// <summary>Ce que le moteur demandera à Windows pour une scène : la scène impose la place, la
/// résolution et la fréquence de chaque écran présent, et ce qui part vers Windows est toujours
/// une disposition valide.</summary>
public class ScenePlannerTests
{
    private static readonly DisplayMode FullHd144 = new(1920, 1080, 144);
    private static readonly DisplayMode FullHd60 = new(1920, 1080, 60);
    private static readonly DisplayMode Uhd60 = new(3840, 2160, 60);

    /// <summary>Un écran branché. <paramref name="lit"/> : où et comment il est allumé en ce
    /// moment (null = éteint).</summary>
    private static DisplayStatus Screen(string id, DisplayMode[] modes, (int X, int Y, DisplayMode Mode, bool Primary)? lit = null) =>
        new(new DisplayRegistryEntry { Id = id, EdidFriendlyName = id, PreferredMode = modes[0], KnownModes = modes.ToList() },
            IsConnectedNow: true,
            IsActiveNow: lit is not null,
            IsPrimaryNow: lit?.Primary ?? false,
            CurrentResolutionWidth: lit?.Mode.Width,
            CurrentResolutionHeight: lit?.Mode.Height,
            CurrentRefreshRateHz: lit?.Mode.RefreshRateHz,
            CurrentPositionX: lit?.X ?? 0,
            CurrentPositionY: lit?.Y ?? 0);

    private static DisplayPlacement On(string id, int x, int y, bool primary = false, DisplayMode? mode = null) => new()
    {
        DisplayRegistryEntryId = id, On = true, Primary = primary, PositionX = x, PositionY = y,
        ResolutionWidth = mode?.Width, ResolutionHeight = mode?.Height, RefreshRateHz = mode?.RefreshRateHz,
    };

    private static Scene SceneOf(params DisplayPlacement[] displays) => new() { Displays = displays.ToList() };

    private static IReadOnlyList<ScreenRect> RectsOf(ScenePlan plan) =>
        plan.Screens.Select(s => new ScreenRect(s.EntryId, s.X, s.Y, s.Mode.Width, s.Mode.Height)).ToArray();

    // Deux écrans côte à côte, allumés ; une télé éteinte.
    private static readonly DisplayStatus[] Desk =
    {
        Screen("gauche", new[] { FullHd144, FullHd60 }, lit: (0, 0, FullHd144, true)),
        Screen("droite", new[] { FullHd144, FullHd60 }, lit: (1920, 0, FullHd60, false)),
        Screen("tele", new[] { Uhd60 }),
    };

    [Fact]
    public void La_scene_impose_place_resolution_et_frequence_a_chaque_ecran()
    {
        var plan = ScenePlanner.Plan(SceneOf(On("gauche", 0, 0, primary: true), On("droite", 0, 1080, mode: FullHd60)), Desk);

        Assert.Equal(new[]
        {
            new PlannedScreen("gauche", 0, 0, FullHd144, IsPrimary: true),
            new PlannedScreen("droite", 0, 1080, FullHd60, IsPrimary: false),
        }, plan.Screens);
        Assert.Empty(plan.Notices);
    }

    [Fact]
    public void L_ecran_principal_est_toujours_a_l_origine()
    {
        var plan = ScenePlanner.Plan(SceneOf(On("gauche", 500, 300), On("droite", 2420, 300, primary: true)), Desk);

        Assert.Equal((0, 0), (plan.Screens[1].X, plan.Screens[1].Y));
        Assert.Equal((-1920, 0), (plan.Screens[0].X, plan.Screens[0].Y));
    }

    [Fact]
    public void Un_ecran_de_la_scene_qui_n_est_pas_branche_est_annonce_et_les_autres_se_recollent()
    {
        // La scène range la télé entre les deux écrans ; la télé n'est pas là.
        var withoutTv = Desk.Where(s => s.Entry.Id != "tele").ToArray();
        var scene = SceneOf(On("gauche", 0, 0, primary: true), On("tele", 1920, 0), On("droite", 5760, 0));

        var plan = ScenePlanner.Plan(scene, withoutTv);

        Assert.Equal(new[] { "gauche", "droite" }, plan.Screens.Select(s => s.EntryId));
        Assert.True(LayoutRules.IsValid(RectsOf(plan)));
        Assert.Single(plan.Notices);
    }

    [Fact]
    public void Sans_ecran_principal_declare_le_premier_le_devient_et_c_est_annonce()
    {
        var plan = ScenePlanner.Plan(SceneOf(On("droite", 0, 0), On("gauche", 1920, 0)), Desk);

        Assert.True(plan.Screens[0].IsPrimary);
        Assert.False(plan.Screens[1].IsPrimary);
        Assert.Single(plan.Notices);
    }

    [Fact]
    public void Une_scene_qui_n_allume_aucun_ecran_branche_est_refusee()
    {
        Assert.Throws<DisplaySceneException>(() => ScenePlanner.Plan(SceneOf(On("absent", 0, 0, primary: true)), Desk));
        Assert.Throws<DisplaySceneException>(() => ScenePlanner.Plan(SceneOf(), Desk));
    }

    [Fact]
    public void Un_ecran_dont_on_ne_connait_aucun_mode_est_refuse()
    {
        var unknown = new DisplayStatus(new DisplayRegistryEntry { Id = "inconnu" }, true, false, false, null, null, null, 0, 0);

        Assert.Throws<DisplaySceneException>(() => ScenePlanner.Plan(SceneOf(On("inconnu", 0, 0, primary: true)), new[] { unknown }));
    }

    [Fact]
    public void En_place_veut_dire_memes_ecrans_memes_places_memes_modes_meme_principal()
    {
        var asIs = SceneOf(On("gauche", 0, 0, primary: true), On("droite", 1920, 0, mode: FullHd60));
        Assert.True(ScenePlanner.Plan(asIs, Desk).IsInPlace(Desk));

        var moved = SceneOf(On("gauche", 0, 0, primary: true), On("droite", 0, 1080, mode: FullHd60));
        var faster = SceneOf(On("gauche", 0, 0, primary: true), On("droite", 1920, 0));
        var otherPrimary = SceneOf(On("gauche", -1920, 0), On("droite", 0, 0, primary: true, mode: FullHd60));
        var fewer = SceneOf(On("gauche", 0, 0, primary: true));
        var more = SceneOf(On("gauche", 0, 0, primary: true), On("droite", 1920, 0, mode: FullHd60), On("tele", 3840, 0));

        Assert.All(new[] { moved, faster, otherPrimary, fewer, more },
            scene => Assert.False(ScenePlanner.Plan(scene, Desk).IsInPlace(Desk)));
    }

    /// <summary>Windows annonce 59,94 Hz là où ses listes disent 59 ou 60 : à moins d'un hertz
    /// près, c'est la même fréquence.</summary>
    [Fact]
    public void Une_frequence_a_moins_d_un_hertz_pres_est_la_meme()
    {
        var tv = new DisplayStatus(new DisplayRegistryEntry { Id = "tele", PreferredMode = Uhd60, KnownModes = { Uhd60 } },
            true, true, true, 3840, 2160, 59.94, 0, 0);

        Assert.True(ScenePlanner.Plan(SceneOf(On("tele", 0, 0, primary: true)), new[] { tv }).IsInPlace(new[] { tv }));
    }

    // ------------------------------------------------------------------ le filet de sécurité

    /// <summary>Les mêmes écrans, que l'utilisateur a déclarés sans risque dans les réglages.</summary>
    private static DisplayStatus[] Trusted(params string[] ids)
    {
        var copy = Desk.Select(s => s with { Entry = new DisplayRegistryEntry
        {
            Id = s.Entry.Id, PreferredMode = s.Entry.PreferredMode, KnownModes = s.Entry.KnownModes, IsRisky = !ids.Contains(s.Entry.Id),
        } }).ToArray();
        return copy;
    }

    private static readonly string[] All = { "gauche", "droite", "tele" };

    [Fact]
    public void Deplacer_un_ecran_sans_changer_son_mode_ne_change_pas_son_image()
    {
        var movedOnly = SceneOf(On("gauche", 0, 0, primary: true), On("droite", 0, 1080, mode: FullHd60));

        Assert.Empty(ScenePlanner.Plan(movedOnly, Desk).ChangedEntryIds(Desk));
        Assert.False(ScenePlanner.Plan(movedOnly, Desk).IsRisky(Desk));
    }

    [Fact]
    public void Allumer_eteindre_ou_changer_de_mode_change_l_image_d_un_ecran()
    {
        // « droite » passe de 60 à 144 Hz, « gauche » s'éteint, la télé s'allume.
        var scene = SceneOf(On("droite", 0, 0, primary: true), On("tele", 1920, 0));

        Assert.Equal(new[] { "droite", "gauche", "tele" }, ScenePlanner.Plan(scene, Desk).ChangedEntryIds(Desk).Order());
    }

    [Fact]
    public void Une_bascule_qui_ne_garde_aucun_ecran_tel_quel_est_a_risque_meme_sur_des_ecrans_surs()
    {
        var tvOnly = SceneOf(On("tele", 0, 0, primary: true));
        var allChangeMode = SceneOf(On("gauche", 0, 0, primary: true, mode: FullHd60), On("droite", 1920, 0, mode: FullHd144));

        Assert.True(ScenePlanner.Plan(tvOnly, Trusted(All)).IsRisky(Trusted(All)));
        Assert.True(ScenePlanner.Plan(allChangeMode, Trusted(All)).IsRisky(Trusted(All)));
    }

    [Fact]
    public void Une_bascule_qui_garde_un_ecran_tel_quel_n_est_a_risque_que_si_elle_change_un_ecran_a_risque()
    {
        var addTv = SceneOf(On("gauche", 0, 0, primary: true), On("droite", 1920, 0, mode: FullHd60), On("tele", 3840, 0));

        Assert.False(ScenePlanner.Plan(addTv, Trusted(All)).IsRisky(Trusted(All)));
        Assert.True(ScenePlanner.Plan(addTv, Trusted("gauche", "droite")).IsRisky(Trusted("gauche", "droite")));
    }

    /// <summary>Quelle que soit la scène (positions quelconques, écrans absents, principal
    /// oublié), ce qui part vers Windows est une disposition valide, avec un seul écran principal,
    /// à l'origine.</summary>
    [Fact]
    public void Le_plan_est_toujours_une_disposition_valide()
    {
        var modes = new[] { FullHd144, Uhd60, new DisplayMode(3440, 1440, 165), new DisplayMode(1080, 1920, 60), new DisplayMode(1280, 720, 60) };
        var genScreen = Gen.Select(Gen.Int[0, modes.Length - 1], Gen.Int[-6000, 6000], Gen.Int[-6000, 6000], Gen.Bool, Gen.Bool);

        genScreen.Array[1, 6].Sample(items =>
        {
            var statuses = items.Select((item, index) => Screen($"s{index}", new[] { modes[item.Item1] }))
                .Where((_, index) => index == 0 || items[index].Item4) // certains écrans ne sont pas branchés
                .ToArray();
            var scene = SceneOf(items.Select((item, index) => On($"s{index}", item.Item2, item.Item3, primary: item.Item5)).ToArray());

            var plan = ScenePlanner.Plan(scene, statuses);

            var primary = plan.Screens.Single(s => s.IsPrimary);
            return LayoutRules.IsValid(RectsOf(plan)) && (primary.X, primary.Y) == (0, 0)
                   && plan.Screens.Count == statuses.Length;
        }, iter: 5_000);
    }

    // ------------------------------------------------------------------ sur les captures réelles

    /// <summary>L'état des écrans d'une capture, tel que le moteur le voit.</summary>
    private static DisplayStatus[] StatusesOf(DiagnosticCapture capture)
    {
        var paths = capture.Topology.ActivePaths.ToList();
        return capture.Topology.Targets.Select(target =>
        {
            var index = paths.FindIndex(p => p.Targets.Contains(target.Ref));
            var path = index >= 0 ? paths[index] : null;
            var entry = new DisplayRegistryEntry
            {
                Id = $"{target.Ref.Adapter}:{target.Ref.TargetId}",
                PreferredMode = target is { PreferredWidth: { } w, PreferredHeight: { } h, PreferredRefreshRateHz: { } hz }
                    ? new DisplayMode(w, h, (int)Math.Round(hz)) : null,
                KnownModes = index >= 0 ? capture.ModesOfActivePaths[index].ToList() : new(),
            };
            return new DisplayStatus(entry, IsConnectedNow: target.IsAvailable ?? false, IsActiveNow: path is not null,
                IsPrimaryNow: path?.IsPrimary ?? false, path?.Width, path?.Height, path?.RefreshRateHz,
                path?.PositionX ?? 0, path?.PositionY ?? 0);
        }).ToArray();
    }

    private static DiagnosticCapture Load(string fileName) =>
        DiagnosticCaptureFile.FromJson(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", fileName)));

    /// <summary>Un bureau réel, relevé tel quel dans une scène, est déjà en place : l'appliquer
    /// ne demanderait aucun changement.</summary>
    [Theory]
    [MemberData(nameof(CaptureFixtureTests.Fixtures), MemberType = typeof(CaptureFixtureTests))]
    public void Un_bureau_reel_releve_tel_quel_est_deja_en_place(string fileName)
    {
        var statuses = StatusesOf(Load(fileName));
        var scene = SceneOf(statuses.Where(s => s.IsActiveNow).Select(s => On(s.Entry.Id, s.CurrentPositionX, s.CurrentPositionY, s.IsPrimaryNow,
            new DisplayMode(s.CurrentResolutionWidth!.Value, s.CurrentResolutionHeight!.Value, (int)Math.Round(s.CurrentRefreshRateHz!.Value)))).ToArray());

        var plan = ScenePlanner.Plan(scene, statuses);

        Assert.True(plan.IsInPlace(statuses));
        Assert.False(plan.IsRisky(statuses));
        Assert.Empty(plan.Notices);
    }

    /// <summary>La scène créée au premier lancement reproduit l'état relevé : écrans et son sont
    /// déjà en place, rien ne bougerait en l'appliquant.</summary>
    [Theory]
    [MemberData(nameof(CaptureFixtureTests.Fixtures), MemberType = typeof(CaptureFixtureTests))]
    public void La_scene_relevee_sur_un_bureau_reel_est_deja_en_place(string fileName)
    {
        var statuses = StatusesOf(Load(fileName));
        var audio = new AudioState(new[] { new AudioOutput("a", "Enceintes"), new AudioOutput("b", "Casque") }, "b");

        var scene = SceneCapture.Scene("Par défaut", statuses, audio);

        Assert.True(ScenePlanner.Plan(scene, statuses).IsInPlace(statuses));
        Assert.Equal("Casque", scene.AudioNamePattern);
        Assert.True(audio.IsInPlace(scene.AudioNamePattern));
        Assert.Single(scene.Displays, d => d.Primary);
        Assert.Equal(statuses.Length, scene.Displays.Count);
    }

    [Fact]
    public void Un_releve_garde_la_place_qu_un_ecran_eteint_avait_dans_la_scene()
    {
        var statuses = new[]
        {
            Desk[0],
            new DisplayStatus(new DisplayRegistryEntry { Id = "eteint" }, IsConnectedNow: true, IsActiveNow: false, false, null, null, null, 0, 0),
        };
        var before = new[] { new DisplayPlacement { DisplayRegistryEntryId = "eteint", PositionX = 1920, PositionY = 300 } };

        var off = SceneCapture.Placements(statuses, before).Single(p => p.DisplayRegistryEntryId == "eteint");

        Assert.False(off.On);
        Assert.Equal((1920, 300), (off.PositionX, off.PositionY));
    }

    /// <summary>Allumer d'un coup tous les écrans branchés d'une machine réelle, en mode
    /// automatique et tous posés au même endroit, donne quand même une disposition valide.</summary>
    [Theory]
    [MemberData(nameof(CaptureFixtureTests.Fixtures), MemberType = typeof(CaptureFixtureTests))]
    public void Tous_les_ecrans_branches_d_une_machine_reelle_s_allument_en_une_disposition_valide(string fileName)
    {
        var statuses = StatusesOf(Load(fileName)).Where(s => s.IsConnectedNow && s.Entry.PreferredMode is not null).ToArray();
        var scene = SceneOf(statuses.Select(s => On(s.Entry.Id, 0, 0, s.IsPrimaryNow)).ToArray());

        var plan = ScenePlanner.Plan(scene, statuses);

        Assert.Equal(statuses.Length, plan.Screens.Count);
        Assert.True(LayoutRules.IsValid(RectsOf(plan)));
    }
}
