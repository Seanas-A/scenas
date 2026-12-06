using DisplayScenes.Core.Layout;

namespace DisplayScenes.Tests.Layout;

/// <summary>La table des scénarios : ce qu'on attend, écrit avant le code. Chaque test décrit un
/// geste de l'utilisateur dans l'éditeur (un écran lâché quelque part) et la disposition exacte
/// qui doit en sortir, en pixels réels, ramenée à l'écran principal en (0,0).</summary>
public class LayoutScenarioTests
{
    private const int W = 1920, H = 1080;

    private static ScreenRect S(string id, int x, int y, int w = W, int h = H) => new(id, x, y, w, h);

    /// <summary>Lâche <paramref name="dropped"/> là où il est dans <paramref name="posed"/>, puis
    /// ramène la disposition à <paramref name="primary"/> en (0,0).</summary>
    private static Dictionary<string, (int X, int Y)> Drop(string dropped, string primary, params ScreenRect[] posed)
    {
        var settled = LayoutSolver.Settle(posed, anchorId: dropped);
        Assert.True(LayoutRules.IsValid(settled), "la disposition obtenue n'est pas valide");
        return LayoutSolver.Normalize(settled, primary).ToDictionary(s => s.Id, s => (s.X, s.Y));
    }

    [Fact]
    public void Ecran_detache_en_diagonale_se_recolle_en_diagonale()
    {
        // A|B en rangée ; D lâché en haut à droite, décollé de 360 px en X et de 420 px en Y.
        var result = Drop("D", "A", S("A", 0, 0), S("B", 1920, 0), S("D", 4200, -1500));

        Assert.Equal((0, 0), result["A"]);
        Assert.Equal((1920, 0), result["B"]);
        // Les deux axes sont corrigés à la fois : D se pose sur B, avec le bord commun minimal.
        Assert.Equal((3840 - LayoutRules.MinSharedEdge, -1080), result["D"]);
    }

    [Fact]
    public void Ecran_du_milieu_deplace_a_droite_les_deux_autres_se_rejoignent()
    {
        // L|M|R ; M lâché au-delà de R, sans rien toucher.
        var result = Drop("M", "L", S("L", 0, 0), S("M", 6000, 0), S("R", 3840, 0));

        Assert.Equal((0, 0), result["L"]);
        Assert.Equal((1920, 0), result["R"]);
        Assert.Equal((3840, 0), result["M"]);
    }

    [Fact]
    public void Echange_quand_l_ecran_lache_depasse_le_milieu_du_voisin()
    {
        // L|M|R ; L lâché sur M, 80 px plus loin que la place de M.
        var result = Drop("L", "L", S("L", 2000, 0), S("M", 1920, 0), S("R", 3840, 0));

        Assert.Equal((-1920, 0), result["M"]);
        Assert.Equal((0, 0), result["L"]);
        Assert.Equal((1920, 0), result["R"]);
    }

    [Fact]
    public void Pas_d_echange_quand_l_ecran_lache_ne_depasse_pas_le_milieu_du_voisin()
    {
        // L|M|R ; L lâché sur la moitié gauche de M : l'ordre ne change pas.
        var result = Drop("L", "L", S("L", 1700, 0), S("M", 1920, 0), S("R", 3840, 0));

        Assert.Equal((0, 0), result["L"]);
        Assert.Equal((1920, 0), result["M"]);
        Assert.Equal((3840, 0), result["R"]);
    }

    [Fact]
    public void Lache_sur_une_jonction_les_voisins_s_ecartent()
    {
        // L|M|R ; un quatrième écran lâché à cheval sur la jonction M|R, à 200 px de son milieu.
        var result = Drop("D", "L", S("L", 0, 0), S("M", 1920, 0), S("R", 3840, 0), S("D", 2680, 0));

        Assert.Equal((0, 0), result["L"]);
        Assert.Equal((1920, 0), result["M"]);
        Assert.Equal((3840, 0), result["D"]);
        Assert.Equal((5760, 0), result["R"]);
    }

    [Fact]
    public void Lache_leger_sur_le_dessus_la_rangee_reste_intacte()
    {
        // L|M|R ; D lâché au-dessus, mordant de 80 px sur M et R.
        var result = Drop("D", "L", S("L", 0, 0), S("M", 1920, 0), S("R", 3840, 0), S("D", 2220, -1000));

        Assert.Equal((0, 0), result["L"]);
        Assert.Equal((1920, 0), result["M"]);
        Assert.Equal((3840, 0), result["R"]);
        Assert.Equal((2220, -1080), result["D"]);
    }

    [Fact]
    public void Ecran_ultralarge_lache_sur_une_jonction_s_insere_aussi()
    {
        // L|M|R en 1080p ; un 3440x1440 lâché centré sur la jonction M|R.
        var result = Drop("D", "L",
            S("L", 0, 0), S("M", 1920, 0), S("R", 3840, 0), S("D", 2120, -180, 3440, 1440));

        Assert.Equal((0, 0), result["L"]);
        Assert.Equal((1920, 0), result["M"]);
        Assert.Equal((3840, -180), result["D"]);
        Assert.Equal((7280, 0), result["R"]);
    }

    [Fact]
    public void Ecran_pont_emmene_loin_les_deux_autres_se_rejoignent_d_abord()
    {
        // X|D|Y ; D (le pont) lâché loin en bas à droite : X et Y referment la rangée, puis le
        // tout rejoint D par le plus court chemin.
        var result = Drop("D", "X", S("X", 0, 0), S("Y", 3840, 0), S("D", 7000, 3000));

        Assert.Equal((0, 0), result["X"]);
        Assert.Equal((1920, 0), result["Y"]);
        Assert.Equal((3840 - LayoutRules.MinSharedEdge, 1080), result["D"]);
    }

    [Fact]
    public void Ecran_pose_exactement_sur_un_autre_part_a_droite()
    {
        // Cas d'un écran qu'on vient d'allumer, sans position : il arrive en (0,0) sur le principal.
        var settled = LayoutSolver.Settle(new[] { S("P", 0, 0), S("N", 0, 0) }, anchorId: "P");

        Assert.Equal(S("P", 0, 0), settled[0]);
        Assert.Equal(S("N", 1920, 0), settled[1]);
    }

    [Fact]
    public void Forme_en_L_le_coin_entre_gauche_et_haut_ne_gene_pas()
    {
        // Gauche et haut ne se touchent que par le coin, mais tous deux sont collés au milieu.
        var layout = new[] { S("gauche", -1920, 0), S("milieu", 0, 0), S("haut", 0, -1080) };

        Assert.True(LayoutRules.IsValid(layout));
        Assert.Equal(layout, LayoutSolver.Settle(layout, anchorId: "milieu"));
        Assert.Equal(layout, LayoutSolver.Settle(layout, anchorId: "haut"));
    }

    [Fact]
    public void Deux_ecrans_relies_seulement_par_le_coin_sont_recolles_par_un_bord()
    {
        var corner = new[] { S("A", 0, 0), S("B", 1920, 1080) };
        Assert.False(LayoutRules.IsValid(corner));

        var settled = LayoutSolver.Settle(corner, anchorId: "A");

        Assert.True(LayoutRules.IsValid(settled));
        Assert.Equal(S("A", 0, 0), settled[0]);
    }

    [Fact]
    public void Disposition_reelle_a_trois_ecrans_ne_bouge_pas()
    {
        // Ultralarge au centre, 1080p à gauche décalé vers le bas, 4K à droite décalé vers le haut.
        var layout = new[]
        {
            S("centre", 0, 0, 3440, 1440),
            S("gauche", -1920, 360, 1920, 1080),
            S("droite", 3440, -720, 3840, 2160),
        };

        Assert.True(LayoutRules.IsValid(layout));
        foreach (var anchor in layout)
            Assert.Equal(layout, LayoutSolver.Settle(layout, anchor.Id));
    }

    [Fact]
    public void Ecran_plus_petit_que_le_bord_minimal_s_attache_par_tout_son_cote()
    {
        // 80x60 : son côté est plus court que le bord commun minimal.
        var settled = LayoutSolver.Settle(new[] { S("P", 0, 0), S("mini", 5000, 5000, 80, 60) }, anchorId: "P");

        Assert.True(LayoutRules.IsValid(settled));
    }

    [Fact]
    public void Un_seul_ecran_ne_bouge_pas()
    {
        var alone = new[] { S("A", 250, -40) };
        Assert.Equal(alone, LayoutSolver.Settle(alone, "A"));
        Assert.Equal(new[] { S("A", 0, 0) }, LayoutSolver.Normalize(alone, "A"));
    }
}
