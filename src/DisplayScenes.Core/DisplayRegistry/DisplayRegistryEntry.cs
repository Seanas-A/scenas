using System.Text.Json.Serialization;
using DisplayScenes.Core.Display;

namespace DisplayScenes.Core.DisplayRegistry;

/// <summary>Un écran déjà vu au moins une fois. Identité = EDID (constructeur+modèle), stable à
/// travers les changements de port (vérifié : déplacer un câble d'un port DP à un autre change
/// l'identifiant de connecteur de Windows mais jamais l'EDID). Persiste même quand l'écran est
/// débranché, pour pouvoir le retrouver au rebranchement et pour que les scènes qui le référencent
/// restent valides hors ligne.</summary>
public sealed class DisplayRegistryEntry
{
    /// <summary>Clé stable : "{EDIDManufactureCode}:{EDIDProductCode}", avec un suffixe "#2", "#3"...
    /// seulement si plusieurs unités identiques sont vues connectées simultanément (l'EDID seul ne
    /// distingue pas deux écrans du même modèle sans numéro de série).</summary>
    public string Id { get; set; } = "";

    /// <summary>Le modèle de l'écran : la clé sans son suffixe d'unité. Deux écrans identiques
    /// ont le même.</summary>
    [JsonIgnore]
    public string ModelKey => Id.Split('#')[0];

    public string EdidFriendlyName { get; set; } = "";

    /// <summary>Nom choisi par l'utilisateur, prioritaire sur EdidFriendlyName. Vide = pas de label.</summary>
    public string? Label { get; set; }

    /// <summary>Si vrai, toute scène qui allume/éteint cet écran arme le filet de sécurité (watchdog)
    /// même si un autre écran reste affiché pendant la bascule. Vrai par défaut pour tout nouvel
    /// écran : protection par défaut, désactivation = choix délibéré dans les réglages avancés.</summary>
    public bool IsRisky { get; set; } = true;

    public DateTimeOffset LastSeen { get; set; }

    public int? LastKnownResolutionWidth { get; set; }
    public int? LastKnownResolutionHeight { get; set; }
    public double? LastKnownRefreshRateHz { get; set; }

    /// <summary>Le mode que l'écran annonce comme préféré (lisible même quand il est éteint).</summary>
    public DisplayMode? PreferredMode { get; set; }

    /// <summary>Les modes relevés la dernière fois que l'écran était allumé : Windows ne les donne
    /// que pour un écran allumé, on les garde pour pouvoir régler une scène écran éteint.</summary>
    public List<DisplayMode> KnownModes { get; set; } = new();

    /// <summary>Nom affiché en priorité : le label si l'utilisateur en a mis un, sinon le nom EDID brut.</summary>
    [JsonIgnore]
    public string DisplayLabel => string.IsNullOrWhiteSpace(Label) ? EdidFriendlyName : Label!;
}
