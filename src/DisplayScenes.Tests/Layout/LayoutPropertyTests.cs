using System.Diagnostics;
using CsCheck;
using DisplayScenes.Core.Layout;
using Xunit.Abstractions;

namespace DisplayScenes.Tests.Layout;

/// <summary>Les garanties, vérifiées sur des milliers de dispositions tirées au hasard : tailles
/// réalistes (1080p, 1440p, ultralarge, 4K, portrait, très petit écran), positions quelconques,
/// y compris des écrans empilés les uns sur les autres ou très éloignés.</summary>
public class LayoutPropertyTests(ITestOutputHelper output)
{
    private static readonly (int W, int H)[] Sizes =
    {
        (1920, 1080), (2560, 1440), (3440, 1440), (3840, 2160), (1366, 768), (1280, 720),
        (1080, 1920), (1440, 2560), (800, 480), (80, 60),
    };

    private static readonly Gen<(int W, int H)> GenSize = Gen.Int[0, Sizes.Length - 1].Select(i => Sizes[i]);

    /// <summary>Entre 1 et 6 écrans. Les positions sont tirées sur une grille grossière une fois
    /// sur deux, pour provoquer souvent des bords exactement alignés et des égalités.</summary>
    private static readonly Gen<ScreenRect[]> GenLayout =
        Gen.Select(GenSize, Gen.Int[-6000, 6000], Gen.Int[-6000, 6000], Gen.Bool)
            .Array[1, 6]
            .Select(items => items
                .Select((item, index) =>
                {
                    var (size, x, y, onGrid) = item;
                    return new ScreenRect($"s{index}", onGrid ? x / 960 * 960 : x, onGrid ? y / 540 * 540 : y, size.W, size.H);
                })
                .ToArray());

    private static readonly Gen<(ScreenRect[] Layout, int Anchor)> GenLayoutWithAnchor =
        GenLayout.SelectMany(layout => Gen.Int[0, layout.Length - 1].Select(anchor => (layout, anchor)));

    [Fact]
    public void Le_resultat_est_toujours_valide()
    {
        GenLayoutWithAnchor.Sample(sample =>
        {
            var settled = LayoutSolver.Settle(sample.Layout, sample.Layout[sample.Anchor].Id);
            return LayoutRules.IsValid(settled);
        }, iter: 20_000);
    }

    /// <summary>Une disposition valide, et d'autres écrans posés n'importe où (y compris dessus).</summary>
    private static readonly Gen<(ScreenRect[] Layout, ScreenRect[] Extras)> GenLayoutWithExtras =
        Gen.Select(GenLayout, GenLayout).Select((layout, extras) => (
            LayoutSolver.Settle(layout, layout[0].Id).ToArray(),
            extras.Select(e => e with { Id = "x" + e.Id }).ToArray()));

    [Fact]
    public void Des_ecrans_ajoutes_autour_d_une_disposition_la_laissent_valide_sans_la_deplacer()
    {
        GenLayoutWithExtras.Sample(sample =>
        {
            var (layout, extras) = sample;
            var placed = LayoutSolver.Attach(layout, extras, layout[0].Id);

            if (placed.Count != extras.Length) return false;
            for (var i = 0; i < extras.Length; i++)
                if (placed[i].Id != extras[i].Id || placed[i].Width != extras[i].Width || placed[i].Height != extras[i].Height) return false;
            return LayoutRules.IsValid(layout.Concat(placed).ToArray());
        }, iter: 20_000);
    }

    [Fact]
    public void Un_ecran_ajoute_deja_bien_colle_reste_a_sa_place()
    {
        var layout = new[] { new ScreenRect("a", 0, 0, 1920, 1080) };
        var beside = new ScreenRect("b", 1920, 0, 1920, 1080);

        Assert.Equal(new[] { beside }, LayoutSolver.Attach(layout, new[] { beside }, "a"));
    }

    [Fact]
    public void L_ancre_ne_bouge_pas_et_chaque_ecran_garde_son_identite_et_sa_taille()
    {
        GenLayoutWithAnchor.Sample(sample =>
        {
            var (layout, anchor) = sample;
            var settled = LayoutSolver.Settle(layout, layout[anchor].Id);

            if (settled.Count != layout.Length || settled[anchor] != layout[anchor]) return false;
            for (var i = 0; i < layout.Length; i++)
            {
                if (settled[i].Id != layout[i].Id) return false;
                if (settled[i].Width != layout[i].Width || settled[i].Height != layout[i].Height) return false;
            }

            return true;
        }, iter: 5_000);
    }

    [Fact]
    public void Une_disposition_valide_ne_bouge_pas_quelle_que_soit_l_ancre()
    {
        GenLayoutWithAnchor.Sample(sample =>
        {
            var valid = LayoutSolver.Settle(sample.Layout, sample.Layout[sample.Anchor].Id);
            return valid.All(anchor => LayoutSolver.Settle(valid, anchor.Id).SequenceEqual(valid));
        }, iter: 5_000);
    }

    [Fact]
    public void Le_resultat_ne_depend_pas_de_l_ordre_des_ecrans_en_entree()
    {
        GenLayoutWithAnchor.Sample(sample =>
        {
            var (layout, anchor) = sample;
            var anchorId = layout[anchor].Id;

            var direct = LayoutSolver.Settle(layout, anchorId).ToDictionary(s => s.Id);
            var reversed = LayoutSolver.Settle(layout.Reverse().ToArray(), anchorId).ToDictionary(s => s.Id);

            return direct.All(pair => reversed[pair.Key] == pair.Value);
        }, iter: 5_000);
    }

    [Fact]
    public void Deplacer_toute_la_disposition_deplace_le_resultat_d_autant()
    {
        Gen.Select(GenLayoutWithAnchor, Gen.Int[-3000, 3000], Gen.Int[-3000, 3000]).Sample(sample =>
        {
            var ((layout, anchor), dx, dy) = sample;
            var shift = new Offset(dx, dy);
            var anchorId = layout[anchor].Id;

            var settledThenMoved = LayoutSolver.Settle(layout, anchorId).Select(s => s.Translate(shift));
            var movedThenSettled = LayoutSolver.Settle(layout.Select(s => s.Translate(shift)).ToArray(), anchorId);

            return settledThenMoved.SequenceEqual(movedThenSettled);
        }, iter: 5_000);
    }

    [Fact]
    public void Normaliser_met_l_ecran_choisi_a_l_origine_sans_changer_la_forme()
    {
        GenLayoutWithAnchor.Sample(sample =>
        {
            var (layout, origin) = sample;
            var normalized = LayoutSolver.Normalize(layout, layout[origin].Id);

            if (normalized[origin].X != 0 || normalized[origin].Y != 0) return false;
            var shift = new Offset(-layout[origin].X, -layout[origin].Y);
            return layout.Select(s => s.Translate(shift)).SequenceEqual(normalized);
        }, iter: 2_000);
    }

    /// <summary>Budget de fluidité : le fantôme d'atterrissage est recalculé à chaque mouvement de
    /// souris, donc la résolution doit rester très en dessous d'une image (16 ms). Le seuil est
    /// large pour ne pas dépendre de la machine ; la valeur mesurée est affichée.</summary>
    [Theory]
    [InlineData(3, 1.0)]
    [InlineData(6, 4.0)]
    public void La_resolution_tient_le_budget_de_temps(int screenCount, double budgetMilliseconds)
    {
        var random = new Random(12345);
        var layouts = Enumerable.Range(0, 300)
            .Select(_ => Enumerable.Range(0, screenCount)
                .Select(i =>
                {
                    var size = Sizes[random.Next(Sizes.Length)];
                    return new ScreenRect($"s{i}", random.Next(-6000, 6000), random.Next(-6000, 6000), size.W, size.H);
                })
                .ToArray())
            .ToArray();

        foreach (var layout in layouts) LayoutSolver.Settle(layout, layout[0].Id); // mise en chauffe

        var watch = Stopwatch.StartNew();
        foreach (var layout in layouts) LayoutSolver.Settle(layout, layout[0].Id);
        var average = watch.Elapsed.TotalMilliseconds / layouts.Length;

        output.WriteLine($"{average:0.000} ms en moyenne pour {screenCount} écrans (budget {budgetMilliseconds} ms)");
        Assert.True(average < budgetMilliseconds,
            $"{average:0.000} ms en moyenne pour {screenCount} écrans (budget {budgetMilliseconds} ms)");
    }
}
