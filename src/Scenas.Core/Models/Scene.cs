using System.Text.Json.Serialization;

namespace Scenas.Core.Models;

/// <summary>Une scène : quels écrans du registre allumer/éteindre, lequel est principal, à quelle
/// position/résolution/fréquence, quel audio, quel raccourci.</summary>
public sealed class Scene
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N")[..8];
    public string Name { get; set; } = "Nouvelle scène";
    public string ColorHex { get; set; } = "#6D8BFF";
    /// <summary>Un caractère de la police d'icônes de Windows ; par défaut, un écran.</summary>
    public string IconGlyph { get; set; } = "\uE7F4";

    /// <summary>Raccourci clavier global, ex. "Ctrl+Alt+1". Vide = aucun.</summary>
    public string Hotkey { get; set; } = "";

    /// <summary>Motif -like du nom du périphérique de lecture par défaut. Vide = ne pas toucher à l'audio.</summary>
    public string AudioNamePattern { get; set; } = "";

    public List<DisplayPlacement> Displays { get; set; } = new();

    /// <summary>Désactive le filet de sécurité (watchdog : confirmation + retour automatique) pour
    /// cette scène précise. Protégée par défaut (false) : c'est le dernier réglage de la page
    /// avancée de la scène, jamais une case qu'on décoche par accident.</summary>
    public bool DisableWatchdog { get; set; }

    /// <summary>Identifiants des écrans à allumer, dans l'ordre déclaré. Calculé depuis Displays,
    /// pas stocké : exclu du JSON pour ne pas dupliquer la même info sous deux formes.</summary>
    [JsonIgnore]
    public IEnumerable<string> OnEntryIds => Displays.Where(d => d.On).Select(d => d.DisplayRegistryEntryId);

    /// <summary>Identifiant de l'écran principal, ou null si aucun n'est marqué.</summary>
    [JsonIgnore]
    public string? PrimaryEntryId => Displays.FirstOrDefault(d => d.On && d.Primary)?.DisplayRegistryEntryId;
}
