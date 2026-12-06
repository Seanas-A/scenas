using DisplayScenes.Core.Layout;
using DisplayScenes.Core.Models;

namespace DisplayScenes.Tests.Layout;

/// <summary>Ce que l'éditeur demande à la géométrie : où l'écran tenu va atterrir, l'accroche
/// d'alignement pendant le glisser, et la remise d'aplomb d'une scène quand on allume ou éteint
/// un écran.</summary>
public class EditorGestureTests
{
    private static ScreenRect S(string id, int x, int y, int w = 1920, int h = 1080) => new(id, x, y, w, h);

    [Fact]
    public void Lacher_a_l_ecart_les_autres_restent_en_place_et_l_ecran_tenu_les_rejoint()
    {
        var before = new[] { S("A", 0, 0), S("B", 1920, 0), S("D", 0, -1080) };

        var after = LayoutSolver.Drop(before, held: S("D", 4200, -1500));

        Assert.Equal(S("A", 0, 0), after[0]);
        Assert.Equal(S("B", 1920, 0), after[1]);
        Assert.Equal(S("D", 3840 - LayoutRules.MinSharedEdge, -1080), after[2]);
    }

    [Fact]
    public void Lacher_sur_une_jonction_le_plus_grand_groupe_reste_en_place()
    {
        var before = new[] { S("L", 0, 0), S("M", 1920, 0), S("R", 3840, 0), S("D", 0, 1080) };

        var after = LayoutSolver.Drop(before, held: S("D", 2680, 0));

        Assert.Equal(S("L", 0, 0), after[0]);
        Assert.Equal(S("M", 1920, 0), after[1]);
        Assert.Equal(S("R", 5760, 0), after[2]);
        Assert.Equal(S("D", 3840, 0), after[3]);
    }

    [Fact]
    public void Lacher_sans_avoir_bouge_ne_change_rien()
    {
        var before = new[] { S("A", 0, 0), S("B", 1920, 200) };
        Assert.Equal(before, LayoutSolver.Drop(before, held: before[1]));
    }

    [Fact]
    public void Un_ecran_seul_reste_ou_on_le_lache()
    {
        var after = LayoutSolver.Drop(new[] { S("A", 0, 0) }, held: S("A", 300, 200));
        Assert.Equal(new[] { S("A", 300, 200) }, after);
    }

    [Fact]
    public void Accroche_les_hauts_s_alignent_quand_ils_sont_a_portee()
    {
        var held = S("D", 2500, 37);
        var snapped = AlignmentGuides.Snap(held, new[] { S("A", 0, 0) }, reach: 60);
        Assert.Equal(S("D", 2500, 0), snapped);
    }

    [Fact]
    public void Accroche_bord_a_bord_et_bas_alignes_en_meme_temps()
    {
        // À 25 px du bord droit de A, et bas à 30 px du bas de A (écran plus petit).
        var held = S("D", 1945, 390, 1280, 720);
        var snapped = AlignmentGuides.Snap(held, new[] { S("A", 0, 0) }, reach: 60);
        Assert.Equal(S("D", 1920, 360, 1280, 720), snapped);
    }

    [Fact]
    public void Accroche_rien_a_portee_aucun_deplacement()
    {
        var held = S("D", 2500, 400);
        Assert.Equal(held, AlignmentGuides.Snap(held, new[] { S("A", 0, 0) }, reach: 60));
    }

    private static DisplayPlacement P(string id, bool on, bool primary, int x, int y, int w = 1920, int h = 1080) => new()
    {
        DisplayRegistryEntryId = id, On = on, Primary = primary, PositionX = x, PositionY = y,
        ResolutionWidth = w, ResolutionHeight = h,
    };

    [Fact]
    public void Scene_seuls_les_ecrans_allumes_font_partie_de_la_disposition()
    {
        var placements = new[] { P("A", true, true, 0, 0), P("B", false, false, 500, 500), P("C", true, false, 1920, 0) };

        var layout = SceneLayout.ActiveRects(placements, _ => null);

        Assert.Equal(new[] { S("A", 0, 0), S("C", 1920, 0) }, layout);
    }

    [Fact]
    public void Scene_un_ecran_qu_on_allume_sans_position_se_range_a_cote_du_principal()
    {
        var placements = new[] { P("A", true, true, 0, 0), P("B", true, false, 0, 0) };

        SceneLayout.Settle(placements, _ => null);

        Assert.Equal((0, 0), (placements[0].PositionX, placements[0].PositionY));
        Assert.Equal((1920, 0), (placements[1].PositionX, placements[1].PositionY));
    }

    [Fact]
    public void Scene_eteindre_l_ecran_du_milieu_referme_le_trou()
    {
        var placements = new[] { P("L", true, true, 0, 0), P("M", false, false, 1920, 0), P("R", true, false, 3840, 0) };

        SceneLayout.Settle(placements, _ => null);

        Assert.Equal((0, 0), (placements[0].PositionX, placements[0].PositionY));
        Assert.Equal((1920, 0), (placements[2].PositionX, placements[2].PositionY));
        Assert.Equal((1920, 0), (placements[1].PositionX, placements[1].PositionY)); // l'écran éteint n'est pas touché
    }

    [Fact]
    public void Scene_changer_d_ecran_principal_le_ramene_a_l_origine_sans_changer_la_forme()
    {
        var placements = new[] { P("A", true, false, 0, 0), P("B", true, true, 1920, 200) };

        SceneLayout.Settle(placements, _ => null);

        Assert.Equal((-1920, -200), (placements[0].PositionX, placements[0].PositionY));
        Assert.Equal((0, 0), (placements[1].PositionX, placements[1].PositionY));
    }

    [Fact]
    public void Scene_la_copie_d_un_placement_est_independante()
    {
        var original = P("A", true, true, 0, 0);
        var copy = original.Clone();
        copy.PositionX = 999;
        copy.On = false;

        Assert.Equal(0, original.PositionX);
        Assert.True(original.On);
    }
}
