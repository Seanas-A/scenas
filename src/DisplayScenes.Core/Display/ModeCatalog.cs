using System.Text.Json.Serialization;

namespace DisplayScenes.Core.Display;

/// <summary>Un mode d'affichage : une résolution et une fréquence.</summary>
public sealed record DisplayMode(int Width, int Height, int RefreshRateHz)
{
    [JsonIgnore]
    public DisplaySize Size => new(Width, Height);
}

/// <summary>Une résolution, en pixels.</summary>
public readonly record struct DisplaySize(int Width, int Height)
{
    public long Area => (long)Width * Height;

    public override string ToString() => $"{Width} × {Height}";
}

/// <summary>Ce qu'un écran sait afficher : ses résolutions et, pour chacune, ses fréquences (elles
/// ne sont pas les mêmes d'une résolution à l'autre). C'est aussi ici, et seulement ici, qu'on
/// décide ce que veut dire « automatique » :
///   - résolution automatique : celle que l'écran annonce comme préférée ;
///   - fréquence automatique : la plus haute que l'écran propose à la résolution retenue.
/// L'éditeur, les cartes et le moteur lisent tous cette même réponse.</summary>
public sealed class ModeCatalog
{
    /// <summary>Fréquence demandée quand on ne sait rien de mieux.</summary>
    public const int StandardRefreshRateHz = 60;

    public static readonly ModeCatalog Unknown = new(Array.Empty<DisplayMode>(), null);

    private readonly Dictionary<DisplaySize, List<int>> _ratesBySize;
    private readonly DisplaySize? _preferredSize;

    private ModeCatalog(IEnumerable<DisplayMode> modes, DisplaySize? preferredSize)
    {
        _ratesBySize = modes
            .GroupBy(mode => mode.Size)
            .ToDictionary(group => group.Key, group => group.Select(mode => mode.RefreshRateHz).Distinct().OrderByDescending(hz => hz).ToList());
        _preferredSize = preferredSize;
        Resolutions = _ratesBySize.Keys.OrderByDescending(size => size.Area).ThenByDescending(size => size.Width).ToList();
    }

    /// <param name="known">Les modes relevés la dernière fois que l'écran était allumé (Windows ne
    /// les donne que pour un écran allumé). Vide si on ne l'a jamais vu allumé.</param>
    /// <param name="preferred">Le mode que l'écran annonce comme préféré, lisible même éteint.</param>
    public static ModeCatalog From(IEnumerable<DisplayMode>? known, DisplayMode? preferred)
    {
        var modes = (known ?? Array.Empty<DisplayMode>()).ToList();

        // Écran jamais vu allumé : on ne connaît que son mode préféré. Beaucoup de téléviseurs
        // annoncent 30 Hz en 4K alors qu'ils tiennent 60 Hz ; plutôt que de les allumer saccadés,
        // on demande la fréquence standard et Windows retient la plus proche qu'il sait faire.
        if (modes.Count == 0 && preferred is not null)
            modes.Add(preferred with { RefreshRateHz = Math.Max(preferred.RefreshRateHz, StandardRefreshRateHz) });

        return new ModeCatalog(modes, preferred?.Size);
    }

    /// <summary>Les résolutions proposées, de la plus grande à la plus petite.</summary>
    public IReadOnlyList<DisplaySize> Resolutions { get; }

    /// <summary>Les fréquences proposées à cette résolution, de la plus haute à la plus basse.</summary>
    public IReadOnlyList<int> RefreshRatesAt(DisplaySize size) =>
        _ratesBySize.TryGetValue(size, out var rates) ? rates : Array.Empty<int>();

    public DisplaySize? AutomaticResolution =>
        _preferredSize is { } preferred && _ratesBySize.ContainsKey(preferred) ? preferred
        : Resolutions.Count > 0 ? Resolutions[0]
        : null;

    public int? AutomaticRefreshRateAt(DisplaySize size) =>
        RefreshRatesAt(size) is { Count: > 0 } rates ? rates[0] : null;

    /// <summary>Le mode que l'écran prendra pour une demande donnée ; chaque valeur absente veut
    /// dire « automatique ». Une valeur demandée est toujours respectée, même si l'écran ne
    /// l'annonce pas : la scène décide. Rend null si on ne connaît aucune résolution.</summary>
    public DisplayMode? Resolve(int? width, int? height, int? refreshRateHz)
    {
        var requested = width is { } w && height is { } h ? new DisplaySize(w, h) : AutomaticResolution;
        if (requested is not { } size) return null;

        return new DisplayMode(size.Width, size.Height,
            refreshRateHz ?? AutomaticRefreshRateAt(size) ?? StandardRefreshRateHz);
    }
}
