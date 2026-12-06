namespace DisplayScenes.Core.Platform;

/// <summary>Ce que Windows dit de ses écrans à un instant donné, en données simples : aucun type
/// de bibliothèque, tout est sérialisable. C'est la frontière entre Windows et le reste du
/// moteur : une capture faite sur n'importe quelle machine peut être rejouée dans les tests, sans
/// le matériel.</summary>
public sealed record TopologySnapshot(
    IReadOnlyList<TargetSnapshot> Targets,
    IReadOnlyList<ActivePathSnapshot> ActivePaths);

/// <summary>Une sortie vidéo telle que Windows la désigne : la carte graphique (numérotée dans
/// l'ordre de la capture, l'identifiant interne de Windows n'ayant aucun sens ailleurs) et le
/// numéro de sortie sur cette carte.</summary>
public sealed record TargetRef(int Adapter, uint TargetId);

/// <summary>Un écran connu de Windows, allumé ou non. Les champs que Windows n'a pas su fournir
/// sont nuls, et la raison est gardée dans <see cref="ReadErrors"/> : sur d'autres machines,
/// savoir ce qui échoue compte autant que ce qui réussit.</summary>
public sealed record TargetSnapshot(
    TargetRef Ref,
    string? EdidManufacturerCode,
    int? EdidProductCode,
    string? FriendlyName,
    bool? IsAvailable,
    int? ConnectorInstance,
    int? PreferredWidth,
    int? PreferredHeight,
    double? PreferredRefreshRateHz,
    IReadOnlyList<string> ReadErrors);

/// <summary>Un écran allumé : où il est dans le bureau, à quelle taille, et sur quelle(s)
/// sortie(s) il s'affiche (plusieurs en mode dupliqué).</summary>
public sealed record ActivePathSnapshot(
    int SourceAdapter,
    uint SourceId,
    IReadOnlyList<TargetRef> Targets,
    int PositionX,
    int PositionY,
    int Width,
    int Height,
    bool IsPrimary,
    double? RefreshRateHz,
    string? Rotation,
    string? Scaling,
    bool IsCloneMember,
    ScaleSnapshot? Scale = null);

/// <summary>Un mode d'affichage proposé par un écran allumé.</summary>
public sealed record DisplayModeSnapshot(int Width, int Height, int RefreshRateHz);
