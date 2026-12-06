using DisplayScenes.Core.Display;
using DisplayScenes.Core.Platform;

namespace DisplayScenes.Tests.Display;

public class ModeCatalogTests
{
    private static readonly DisplaySize Uhd = new(3840, 2160);
    private static readonly DisplaySize FullHd = new(1920, 1080);

    /// <summary>Un écran dont les fréquences changent avec la résolution, comme il en existe.</summary>
    private static readonly DisplayMode[] Listed =
    {
        new(1920, 1080, 60), new(1920, 1080, 120), new(1920, 1080, 50),
        new(3840, 2160, 30), new(3840, 2160, 60),
        new(1280, 720, 60),
    };

    private static ModeCatalog Catalog(DisplayMode? preferred = null) =>
        ModeCatalog.From(Listed, preferred ?? new DisplayMode(3840, 2160, 30));

    [Fact]
    public void Les_resolutions_vont_de_la_plus_grande_a_la_plus_petite()
    {
        Assert.Equal(new[] { Uhd, FullHd, new DisplaySize(1280, 720) }, Catalog().Resolutions);
    }

    [Fact]
    public void Les_frequences_dependent_de_la_resolution()
    {
        Assert.Equal(new[] { 60, 30 }, Catalog().RefreshRatesAt(Uhd));
        Assert.Equal(new[] { 120, 60, 50 }, Catalog().RefreshRatesAt(FullHd));
        Assert.Empty(Catalog().RefreshRatesAt(new DisplaySize(800, 600)));
    }

    [Fact]
    public void Automatique_veut_dire_resolution_preferee_et_frequence_la_plus_haute()
    {
        Assert.Equal(Uhd, Catalog().AutomaticResolution);
        Assert.Equal(new DisplayMode(3840, 2160, 60), Catalog().Resolve(null, null, null));
    }

    [Fact]
    public void Resolution_choisie_et_frequence_automatique_prend_la_plus_haute_a_cette_resolution()
    {
        Assert.Equal(new DisplayMode(1920, 1080, 120), Catalog().Resolve(1920, 1080, null));
    }

    [Fact]
    public void Une_valeur_choisie_dans_la_scene_est_toujours_respectee()
    {
        Assert.Equal(new DisplayMode(1920, 1080, 50), Catalog().Resolve(1920, 1080, 50));
        Assert.Equal(new DisplayMode(3840, 2160, 30), Catalog().Resolve(null, null, 30));
        // Même une résolution que l'écran n'annonce pas : la scène décide, à la fréquence standard.
        Assert.Equal(new DisplayMode(1600, 900, 60), Catalog().Resolve(1600, 900, null));
    }

    [Fact]
    public void Si_la_resolution_preferee_n_est_pas_proposee_automatique_prend_la_plus_grande()
    {
        Assert.Equal(Uhd, Catalog(preferred: new DisplayMode(5120, 2880, 60)).AutomaticResolution);
    }

    [Theory]
    [InlineData(30, 60)]    // téléviseur 4K qui annonce 30 Hz : on demande la fréquence standard
    [InlineData(60, 60)]
    [InlineData(144, 144)]  // un écran rapide garde sa fréquence préférée
    public void Un_ecran_jamais_vu_allume_n_offre_que_son_mode_prefere(int preferredHz, int expectedHz)
    {
        var catalog = ModeCatalog.From(known: null, new DisplayMode(3840, 2160, preferredHz));

        Assert.Equal(new[] { Uhd }, catalog.Resolutions);
        Assert.Equal(new DisplayMode(3840, 2160, expectedHz), catalog.Resolve(null, null, null));
    }

    [Fact]
    public void Un_ecran_dont_on_ne_sait_rien_n_a_pas_de_mode_automatique()
    {
        Assert.Null(ModeCatalog.Unknown.Resolve(null, null, null));
        Assert.Null(ModeCatalog.From(known: null, preferred: null).AutomaticResolution);
        // Mais une résolution choisie dans la scène suffit à décider.
        Assert.Equal(new DisplayMode(1920, 1080, 60), ModeCatalog.Unknown.Resolve(1920, 1080, null));
    }

    /// <summary>Sur les captures réelles : le mode automatique de chaque écran allumé est un mode
    /// que cet écran propose réellement, à sa résolution préférée.</summary>
    [Theory]
    [MemberData(nameof(Platform.CaptureFixtureTests.Fixtures), MemberType = typeof(Platform.CaptureFixtureTests))]
    public void Sur_une_capture_reelle_le_mode_automatique_est_un_mode_propose(string fileName)
    {
        var capture = DiagnosticCaptureFile.FromJson(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", fileName)));

        for (var i = 0; i < capture.Topology.ActivePaths.Count; i++)
        {
            var target = capture.Topology.Targets.Single(t => t.Ref == capture.Topology.ActivePaths[i].Targets[0]);
            if (target.PreferredWidth is not { } width || target.PreferredHeight is not { } height) continue;

            var preferred = new DisplayMode(width, height, (int)Math.Round(target.PreferredRefreshRateHz ?? 0));
            var automatic = ModeCatalog.From(capture.ModesOfActivePaths[i], preferred).Resolve(null, null, null);

            Assert.NotNull(automatic);
            Assert.Equal(preferred.Size, automatic.Size);
            Assert.Contains(automatic, capture.ModesOfActivePaths[i]);
            Assert.True(automatic.RefreshRateHz >= preferred.RefreshRateHz);
        }
    }
}
