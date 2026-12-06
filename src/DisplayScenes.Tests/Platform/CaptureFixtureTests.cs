using DisplayScenes.Core.Layout;
using DisplayScenes.Core.Platform;

namespace DisplayScenes.Tests.Platform;

/// <summary>Les captures réelles (dossier Fixtures) : ce que Windows a renvoyé sur de vraies
/// machines, enregistré par la commande « capture » de l'outil de diagnostic. Chaque nouvelle
/// machine capturée devient un jeu d'essai de plus, vérifié ici sans son matériel.</summary>
public class CaptureFixtureTests
{
    public static IEnumerable<object[]> Fixtures() =>
        Directory.GetFiles(Path.Combine(AppContext.BaseDirectory, "Fixtures"), "*.json")
            .Select(path => new object[] { Path.GetFileName(path) });

    private static DiagnosticCapture Load(string fileName) =>
        DiagnosticCaptureFile.FromJson(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", fileName)));

    [Fact]
    public void Il_existe_au_moins_une_capture()
    {
        Assert.NotEmpty(Fixtures());
    }

    [Theory]
    [MemberData(nameof(Fixtures))]
    public void La_capture_se_relit_et_se_reecrit_a_l_identique(string fileName)
    {
        var capture = Load(fileName);

        Assert.Equal(DiagnosticCaptureFile.CurrentFormatVersion, capture.FormatVersion);
        var rewritten = DiagnosticCaptureFile.FromJson(DiagnosticCaptureFile.ToJson(capture));
        Assert.Equal(DiagnosticCaptureFile.ToJson(capture), DiagnosticCaptureFile.ToJson(rewritten));
    }

    [Theory]
    [MemberData(nameof(Fixtures))]
    public void Chaque_ecran_allume_renvoie_a_une_sortie_connue(string fileName)
    {
        var topology = Load(fileName).Topology;

        Assert.NotEmpty(topology.ActivePaths);
        foreach (var path in topology.ActivePaths)
        {
            Assert.NotEmpty(path.Targets);
            Assert.All(path.Targets, target => Assert.Contains(topology.Targets, known => known.Ref == target));
        }
    }

    [Theory]
    [MemberData(nameof(Fixtures))]
    public void Un_seul_ecran_principal_et_il_est_a_l_origine(string fileName)
    {
        var primary = Assert.Single(Load(fileName).Topology.ActivePaths, path => path.IsPrimary);
        Assert.Equal((0, 0), (primary.PositionX, primary.PositionY));
    }

    /// <summary>La disposition que Windows utilisait réellement respecte notre définition d'une
    /// disposition valide, et le solveur la laisse telle quelle : on ne dérange jamais un bureau
    /// qui marche. (En mode dupliqué, plusieurs sorties partagent un même écran du bureau : on ne
    /// compte donc chaque source qu'une fois.)</summary>
    [Theory]
    [MemberData(nameof(Fixtures))]
    public void La_disposition_reelle_est_valide_et_le_solveur_ne_la_touche_pas(string fileName)
    {
        var layout = Load(fileName).Topology.ActivePaths
            .Select(path => new ScreenRect($"{path.SourceAdapter}:{path.SourceId}", path.PositionX, path.PositionY, path.Width, path.Height))
            .ToArray();

        Assert.True(LayoutRules.IsValid(layout));
        foreach (var anchor in layout)
            Assert.Equal(layout, LayoutSolver.Settle(layout, anchor.Id));
    }

    [Theory]
    [MemberData(nameof(Fixtures))]
    public void Les_modes_sont_listes_pour_chaque_ecran_allume(string fileName)
    {
        var capture = Load(fileName);

        Assert.Equal(capture.Topology.ActivePaths.Count, capture.ModesOfActivePaths.Count);
        for (var i = 0; i < capture.Topology.ActivePaths.Count; i++)
        {
            var path = capture.Topology.ActivePaths[i];
            Assert.Contains(capture.ModesOfActivePaths[i], mode => mode.Width == path.Width && mode.Height == path.Height);
        }
    }
}
