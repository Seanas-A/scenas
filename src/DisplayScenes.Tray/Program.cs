namespace DisplayScenes.Tray;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        using var mutex = new Mutex(initiallyOwned: true, name: "DisplayScenes.Tray.SingleInstance", out var createdNew);
        if (!createdNew)
        {
            MessageBox.Show(
                "Scènes d'écrans tourne déjà (icône dans la zone de notification).",
                "Déjà lancé", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        ApplicationConfiguration.Initialize();
        Application.Run(new TrayContext());
    }
}
