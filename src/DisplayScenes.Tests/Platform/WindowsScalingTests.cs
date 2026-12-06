using DisplayScenes.Core.Platform;

namespace DisplayScenes.Tests.Platform;

/// <summary>Windows répond par des rangs comptés depuis la valeur recommandée ; on vérifie leur
/// traduction en pourcentages, y compris les réponses qu'on refuse de lire.</summary>
public class WindowsScalingTests
{
    [Theory]
    // rangs (minimum, en cours, maximum) -> pourcentages (en cours, recommandé, maximum)
    [InlineData(0, 0, 3, 100, 100, 175)]    // recommandé 100 %, réglé sur le recommandé
    [InlineData(0, 1, 3, 125, 100, 175)]    // agrandi d'un cran par l'utilisateur
    [InlineData(-4, 0, 3, 200, 200, 300)]   // recommandé 200 %
    [InlineData(-4, -4, 3, 100, 200, 300)]  // recommandé 200 %, ramené à 100 %
    [InlineData(-2, 5, 2, 200, 150, 200)]   // valeur en cours hors bornes : ramenée au maximum
    public void Les_rangs_de_Windows_deviennent_des_pourcentages(
        int minimum, int current, int maximum, int currentPercent, int recommendedPercent, int maximumPercent)
    {
        Assert.Equal(
            new ScaleSnapshot(currentPercent, recommendedPercent, maximumPercent),
            WindowsScaling.FromRanks(minimum, current, maximum));
    }

    [Theory]
    [InlineData(1, 1, 3)]     // un minimum positif n'a pas de sens
    [InlineData(-2, 0, -1)]   // un maximum sous le recommandé non plus
    [InlineData(-8, 0, 8)]    // au-delà des pourcentages connus
    public void Une_reponse_illisible_donne_inconnu(int minimum, int current, int maximum)
    {
        Assert.Null(WindowsScaling.FromRanks(minimum, current, maximum));
    }
}
