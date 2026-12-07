using CsCheck;
using DisplayScenes.App;

namespace DisplayScenes.Tests.App;

/// <summary>La grille des cartes de scènes : elle remplit toujours toute la largeur, et on y
/// range les scènes dans l'ordre qu'on veut.</summary>
public class CardGridLayoutTests
{
    private const double Min = 340;
    private const double Gap = 16;

    /// <summary>Le cas qui faisait un grand vide à droite : la place de 2,9 cartes.</summary>
    [Fact]
    public void Une_largeur_de_presque_trois_cartes_donne_deux_colonnes_qui_remplissent_tout()
    {
        var width = 2.9 * Min + 2 * Gap;

        var fit = CardGridLayout.FitColumns(width, Min, Gap);

        Assert.Equal(2, fit.Columns);
        Assert.Equal(width, 2 * fit.ItemWidth + Gap, precision: 6);
    }

    [Fact]
    public void Une_largeur_trop_petite_garde_une_colonne()
    {
        Assert.Equal(new CardGridLayout.Fit(1, 200), CardGridLayout.FitColumns(200, Min, Gap));
        Assert.Equal(1, CardGridLayout.FitColumns(double.PositiveInfinity, Min, Gap).Columns);
    }

    /// <summary>Quelle que soit la largeur : les colonnes remplissent tout, aucune n'est plus
    /// étroite que le minimum, et une colonne de plus ne tiendrait pas.</summary>
    [Fact]
    public void Les_colonnes_remplissent_toujours_toute_la_largeur()
    {
        Gen.Double[Min, 6000].Sample(width =>
        {
            var fit = CardGridLayout.FitColumns(width, Min, Gap);
            var used = fit.Columns * fit.ItemWidth + (fit.Columns - 1) * Gap;
            var oneMore = (fit.Columns + 1) * Min + fit.Columns * Gap;
            return Math.Abs(used - width) < 1e-6 && fit.ItemWidth >= Min - 1e-9 && oneMore > width;
        }, iter: 10_000);
    }

    [Fact]
    public void Le_milieu_d_une_case_designe_cette_case()
    {
        var fit = CardGridLayout.FitColumns(1100, Min, Gap); // trois colonnes
        const double rowHeight = 300;

        for (var index = 0; index < 7; index++)
        {
            var (x, y) = CardGridLayout.SlotOrigin(index, fit, rowHeight, Gap);
            Assert.Equal(index, CardGridLayout.SlotAt(x + fit.ItemWidth / 2, y + rowHeight / 2, fit, rowHeight, Gap, slotCount: 7));
        }
        Assert.Equal((0d, 316d), CardGridLayout.SlotOrigin(3, fit, rowHeight, Gap));
    }

    [Fact]
    public void Un_point_hors_de_la_grille_designe_la_case_la_plus_proche()
    {
        var fit = CardGridLayout.FitColumns(1100, Min, Gap);

        Assert.Equal(0, CardGridLayout.SlotAt(-500, -500, fit, 300, Gap, slotCount: 5));
        Assert.Equal(2, CardGridLayout.SlotAt(9000, 10, fit, 300, Gap, slotCount: 5));
        Assert.Equal(4, CardGridLayout.SlotAt(9000, 9000, fit, 300, Gap, slotCount: 5));
    }

    /// <summary>Déplacer une scène la met à la place visée sans toucher à l'ordre des autres.</summary>
    [Fact]
    public void Deplacer_un_element_ne_change_pas_l_ordre_des_autres()
    {
        Gen.Int[1, 12].SelectMany(count => Gen.Select(Gen.Const(count), Gen.Int[0, count - 1], Gen.Int[0, count - 1]))
            .Sample(sample =>
            {
                var (count, from, to) = sample;
                var items = Enumerable.Range(0, count).ToList();

                CardGridLayout.Move(items, from, to);

                return items[to] == from
                       && items.Where(i => i != from).SequenceEqual(Enumerable.Range(0, count).Where(i => i != from));
            }, iter: 5_000);
    }
}
