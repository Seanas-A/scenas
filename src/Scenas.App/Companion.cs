using System.Diagnostics;
using System.IO;
using Scenas.Core.Startup;

namespace Scenas.App;

/// <summary>Le programme résident (icône de la zone de notification, raccourcis), livré à côté
/// de la fenêtre. La fenêtre le lance si besoin, pour qu'ouvrir Scenas suffise à tout démarrer.</summary>
internal static class Companion
{
    private const string ProcessName = "Scenas.Tray";

    public static void EnsureRunning()
    {
        if (Process.GetProcessesByName(ProcessName).Length > 0) return;

        var path = Path.Combine(AppContext.BaseDirectory, ProcessName + ".exe");
        if (File.Exists(path))
            Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
    }

    /// <summary>À la désinstallation : arrête le programme résident et retire son démarrage
    /// avec Windows. Les scènes et les réglages de l'utilisateur ne sont pas touchés.</summary>
    public static void Remove()
    {
        foreach (var process in Process.GetProcessesByName(ProcessName))
        {
            try { process.Kill(); process.WaitForExit(5000); }
            catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception) { }
        }
        AutoStart.SetEnabled(false, "");
    }
}
