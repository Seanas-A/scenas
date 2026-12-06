using System.Windows;
using System.Windows.Threading;

namespace DisplayScenes.App;

public partial class App : Application
{
    private System.Threading.Mutex? _instanceMutex;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        // Une seule fenêtre gestionnaire à la fois : si une instance tourne déjà, le tray l'a
        // normalement déjà retrouvée et mise au premier plan avant de lancer celle-ci, mais on
        // se protège quand même d'un double-lancement direct.
        _instanceMutex = new System.Threading.Mutex(true, "DisplayScenes.App.SingleInstance", out var createdNew);
        if (!createdNew)
        {
            Shutdown();
            return;
        }

        DispatcherUnhandledException += (_, ex) =>
        {
            MessageBox.Show($"Erreur inattendue : {ex.Exception.Message}", "Scènes d'écrans",
                MessageBoxButton.OK, MessageBoxImage.Error);
            ex.Handled = true;
        };

        var openOnSettings = e.Args.Contains("--settings", StringComparer.OrdinalIgnoreCase);
        var window = new MainWindow(openOnSettings);
        window.Show();
    }
}
