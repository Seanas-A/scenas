using System.Windows;
using System.Windows.Threading;
using Velopack;

namespace Scenas.App;

public partial class App : Application
{
    private System.Threading.Mutex? _instanceMutex;

    [STAThread]
    private static void Main()
    {
        // Doit rester la toute première instruction : pendant une installation, une mise à jour
        // ou une désinstallation, l'installeur relance ce programme juste pour ces étapes, et
        // tout ce qui serait écrit avant s'exécuterait aussi à ces moments-là.
        VelopackApp.Build()
            .OnBeforeUninstallFastCallback(_ => Companion.Remove())
            .Run();

        var app = new App();
        app.InitializeComponent();
        app.Run();
    }

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        // Une seule fenêtre gestionnaire à la fois : si une instance tourne déjà, le tray l'a
        // normalement déjà retrouvée et mise au premier plan avant de lancer celle-ci, mais on
        // se protège quand même d'un double-lancement direct.
        _instanceMutex = new System.Threading.Mutex(true, "Scenas.App.SingleInstance", out var createdNew);
        if (!createdNew)
        {
            Shutdown();
            return;
        }

        DispatcherUnhandledException += (_, ex) =>
        {
            MessageBox.Show($"Erreur inattendue : {ex.Exception.Message}", "Scenas",
                MessageBoxButton.OK, MessageBoxImage.Error);
            ex.Handled = true;
        };

        Companion.EnsureRunning();

        var openOnSettings = e.Args.Contains("--settings", StringComparer.OrdinalIgnoreCase);
        var window = new MainWindow(openOnSettings);
        window.Show();
    }
}
