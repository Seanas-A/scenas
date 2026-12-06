using CsCheck;
using DisplayScenes.Core.Layout;

namespace DisplayScenes.Tests.Layout;

/// <summary>La primitive unique : le plus petit déplacement qui met un groupe d'écrans en contact
/// valide avec un autre, sans rien recouvrir. Elle sert autant à écarter qu'à rapprocher.</summary>
public class ContactGeometryTests
{
    private static readonly Metric Pixels = new(1, 1);

    private static ScreenRect S(string id, int x, int y, int w = 1920, int h = 1080) => new(id, x, y, w, h);

    private static Offset Nearest(ScreenRect unit, params ScreenRect[] block) =>
        ContactGeometry.NearestContactTranslation(new[] { unit }, block, Pixels);

    [Fact]
    public void Deja_en_contact_valide_aucun_deplacement()
    {
        Assert.Equal(Offset.Zero, Nearest(S("u", 1920, 300), S("b", 0, 0)));
    }

    [Fact]
    public void Ecart_horizontal_comble_tout_droit()
    {
        Assert.Equal(new Offset(-500, 0), Nearest(S("u", 2420, 0), S("b", 0, 0)));
    }

    [Fact]
    public void Recouvrement_leger_sortie_par_le_plus_court()
    {
        // u mord de 30 px sur le bord droit de b.
        Assert.Equal(new Offset(30, 0), Nearest(S("u", 1890, 0), S("b", 0, 0)));
    }

    [Fact]
    public void Contact_par_le_coin_glisse_jusqu_au_bord_commun_minimal()
    {
        // Coin bas-droit de b contre coin haut-gauche de u : deux solutions à égale distance
        // (glisser à gauche ou remonter). Le départage préfère le déplacement horizontal.
        Assert.Equal(new Offset(-LayoutRules.MinSharedEdge, 0), Nearest(S("u", 1920, 1080), S("b", 0, 0)));
    }

    [Fact]
    public void Bord_commun_trop_court_il_est_allonge_jusqu_au_minimum()
    {
        // u touche le bord droit de b, mais sur 40 px seulement.
        var offset = Nearest(S("u", 1920, 1040), S("b", 0, 0));
        Assert.Equal(new Offset(0, -(LayoutRules.MinSharedEdge - 40)), offset);
    }

    [Fact]
    public void Un_creneau_exactement_a_la_taille_est_une_position_valide()
    {
        // Deux écrans laissent entre eux un vide de 1920 px : u, lâché en mordant de 20 px sur
        // celui de droite, y entre pile. Cette position n'existe que pour un seul décalage en X.
        var left = S("g", 0, 0);
        var right = S("d", 3840, 0);
        Assert.Equal(new Offset(-20, 0), Nearest(S("u", 1940, 15), left, right));
    }

    [Fact]
    public void Une_position_qui_recouvrirait_un_autre_ecran_du_bloc_est_ecartee()
    {
        // u est à droite de g, décollé de 100 px. Se coller à g le ferait mordre sur d, placé
        // juste en dessous : la primitive ne retient donc jamais cette position.
        var g = S("g", 0, 0);
        var d = S("d", 1920, 540);
        var u = S("u", 2020, 0);

        var offset = Nearest(u, g, d);
        var moved = u.Translate(offset);

        Assert.False(LayoutRules.Overlap(moved, g));
        Assert.False(LayoutRules.Overlap(moved, d));
        Assert.True(LayoutRules.Attached(moved, g) || LayoutRules.Attached(moved, d));
    }

    [Fact]
    public void La_metrique_compte_les_distances_en_proportion_de_l_ecran_de_reference()
    {
        // u recouvre b de 1000 px en largeur et de 900 px en hauteur. En pixels, sortir par le
        // haut ou le bas est plus court (900 < 1000) ; rapporté à un écran 1920x1080, c'est la
        // sortie horizontale qui l'est (1000/1920 < 900/1080).
        var b = S("b", 0, 0);
        var u = S("u", 920, 180);

        Assert.Equal(new Offset(0, 900), ContactGeometry.NearestContactTranslation(new[] { u }, new[] { b }, Pixels));
        Assert.Equal(new Offset(1000, 0),
            ContactGeometry.NearestContactTranslation(new[] { u }, new[] { b }, new Metric(1920, 1080)));
    }

    private static readonly Gen<ScreenRect> GenScreen =
        Gen.Select(Gen.Int[-5000, 5000], Gen.Int[-5000, 5000], Gen.Int[40, 4000], Gen.Int[40, 2500])
            .Select(t => new ScreenRect("x", t.Item1, t.Item2, t.Item3, t.Item4));

    [Fact]
    public void Apres_deplacement_les_deux_ecrans_sont_attaches_sans_recouvrement()
    {
        Gen.Select(GenScreen, GenScreen).Sample(pair =>
        {
            var (unit, block) = pair;
            var moved = unit.Translate(ContactGeometry.NearestContactTranslation(new[] { unit }, new[] { block }, Pixels));
            return LayoutRules.Attached(moved, block) && !LayoutRules.Overlap(moved, block);
        }, iter: 20_000);
    }

    /// <summary>Exactitude : aucune position valide n'est strictement plus proche que celle
    /// renvoyée. Vérifié par force brute sur de petites coordonnées.</summary>
    [Fact]
    public void Aucune_position_valide_n_est_plus_proche_que_celle_renvoyee()
    {
        var genSmall = Gen.Select(Gen.Int[-12, 12], Gen.Int[-12, 12], Gen.Int[1, 9], Gen.Int[1, 9])
            .Select(t => new ScreenRect("x", t.Item1, t.Item2, t.Item3, t.Item4));

        Gen.Select(genSmall, genSmall, genSmall).Sample(sample =>
        {
            var (unit, first, second) = sample;
            if (LayoutRules.Overlap(first, second)) return true; // un bloc ne se recouvre pas lui-même

            var block = new[] { first, second };
            var found = ContactGeometry.NearestContactTranslation(new[] { unit }, block, Pixels);
            var foundCost = (long)found.X * found.X + (long)found.Y * found.Y;

            for (var dx = -45; dx <= 45; dx++)
            {
                for (var dy = -45; dy <= 45; dy++)
                {
                    if ((long)dx * dx + (long)dy * dy >= foundCost) continue;

                    var candidate = unit.Translate(new Offset(dx, dy));
                    var valid = !block.Any(b => LayoutRules.Overlap(candidate, b)) &&
                                block.Any(b => LayoutRules.Attached(candidate, b));
                    if (valid) return false;
                }
            }

            return true;
        }, iter: 3_000);
    }
}
