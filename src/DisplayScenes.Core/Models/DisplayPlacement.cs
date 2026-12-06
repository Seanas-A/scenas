namespace DisplayScenes.Core.Models;

/// <summary>État voulu pour un écran du registre, dans une scène. La position est libre (mêmes
/// coordonnées que la topologie Windows réelle), fixée par glisser-déposer dans l'éditeur — plus
/// de côté gauche/droite imposé. Résolution/fréquence/HDR sont optionnels : non précisés, le
/// moteur garde le mode préféré de l'écran (EDID) au moment de l'allumer.</summary>
public sealed class DisplayPlacement
{
    public string DisplayRegistryEntryId { get; set; } = "";
    public bool On { get; set; }
    public bool Primary { get; set; }
    public int PositionX { get; set; }
    public int PositionY { get; set; }
    public int? ResolutionWidth { get; set; }
    public int? ResolutionHeight { get; set; }
    public int? RefreshRateHz { get; set; }
    public bool? Hdr { get; set; }

    /// <summary>Copie indépendante : l'éditeur travaille dessus, pour qu'« Annuler » ne laisse
    /// aucune trace dans la scène d'origine.</summary>
    public DisplayPlacement Clone() => (DisplayPlacement)MemberwiseClone();
}
