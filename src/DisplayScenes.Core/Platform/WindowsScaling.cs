using System.Runtime.InteropServices;

namespace DisplayScenes.Core.Platform;

/// <summary>La mise à l'échelle d'un écran allumé (le pourcentage des paramètres d'affichage de
/// Windows) : la valeur en cours, celle que Windows recommande pour cet écran et la plus grande
/// qu'il propose.</summary>
public sealed record ScaleSnapshot(int CurrentPercent, int RecommendedPercent, int MaximumPercent);

/// <summary>Lit la mise à l'échelle auprès de Windows. Lecture seule.
/// Windows ne documente pas cette requête (type −3 de DisplayConfigGetDeviceInfo) ; c'est pourtant
/// celle qu'utilisent ses propres paramètres d'affichage. Elle répond par des rangs dans la liste
/// des pourcentages proposés, comptés à partir de la valeur recommandée. Si la réponse sort de ce
/// qu'on sait lire, on rend « inconnu » plutôt qu'un chiffre douteux.</summary>
public static class WindowsScaling
{
    private static readonly int[] Steps = { 100, 125, 150, 175, 200, 225, 250, 300, 350, 400, 450, 500 };

    private const int GetDpiScale = -3;

    public static ScaleSnapshot? Read(uint adapterLowPart, int adapterHighPart, uint sourceId)
    {
        var request = new DpiScaleRequest
        {
            Type = GetDpiScale,
            Size = (uint)Marshal.SizeOf<DpiScaleRequest>(),
            AdapterLowPart = adapterLowPart,
            AdapterHighPart = adapterHighPart,
            SourceId = sourceId,
        };
        if (DisplayConfigGetDeviceInfo(ref request) != 0) return null;

        return FromRanks(request.MinimumRank, request.CurrentRank, request.MaximumRank);
    }

    /// <summary>Traduit les rangs de Windows en pourcentages. Le rang 0 est la valeur recommandée ;
    /// le rang minimal (négatif ou nul) correspond à 100 %.</summary>
    public static ScaleSnapshot? FromRanks(int minimumRank, int currentRank, int maximumRank)
    {
        if (minimumRank > 0 || maximumRank < 0) return null;

        var recommended = -minimumRank;
        var current = recommended + Math.Clamp(currentRank, minimumRank, maximumRank);
        var maximum = recommended + maximumRank;
        if (maximum >= Steps.Length) return null;

        return new ScaleSnapshot(Steps[current], Steps[recommended], Steps[maximum]);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct DpiScaleRequest
    {
        public int Type;
        public uint Size;
        public uint AdapterLowPart;
        public int AdapterHighPart;
        public uint SourceId;
        public int MinimumRank;
        public int CurrentRank;
        public int MaximumRank;
    }

    [DllImport("user32.dll")]
    private static extern int DisplayConfigGetDeviceInfo(ref DpiScaleRequest request);
}
