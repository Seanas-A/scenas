using System.Diagnostics;
using System.Runtime.InteropServices;
using DisplayScenes.Core;
using DisplayScenes.Core.Display;
using DisplayScenes.Core.Hotkeys;
using DisplayScenes.Core.Models;
using DisplayScenes.Core.Startup;
using DisplayScenes.Core.Storage;

namespace DisplayScenes.Tray;

/// <summary>
/// Le process résident : icône de la zone de notification, menu natif, raccourcis clavier
/// globaux, filet de sécurité pour les scènes risquées. Fonctionne seul, sans avoir besoin que
/// DisplayScenes.App soit ouvert — c'est ce qui garde "Ctrl+Alt+1 récupère à l'aveugle" vrai
/// même quand le gestionnaire n'est pas lancé.
/// </summary>
internal sealed class TrayContext : ApplicationContext
{
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr hWnd);
    [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);
    private const int SW_RESTORE = 9;

    private readonly NotifyIcon _icon;
    private readonly HotkeyWindow _hotkeyWindow = new();
    private readonly FileSystemWatcher _watcher;
    private readonly System.Windows.Forms.Timer _reloadDebounce = new() { Interval = 300 };
    private System.Windows.Forms.Timer? _revertTimer;

    private List<Scene> _scenes = new();
    private readonly Dictionary<int, Scene> _hotkeyMap = new();
    private SceneEngine.PreviousState? _pendingRevertTo;

    public TrayContext()
    {
        _icon = new NotifyIcon
        {
            Icon = TrayIconFactory.CreateAppIcon(),
            Text = "Scènes d'écrans",
            Visible = true,
        };
        _icon.MouseUp += (_, e) =>
        {
            if (e.Button is MouseButtons.Left or MouseButtons.Right)
                ShowMenu();
        };
        _icon.DoubleClick += (_, _) => OpenManager();
        _icon.BalloonTipClicked += (_, _) => CancelPendingRevert();

        _hotkeyWindow.HotkeyPressed += id =>
        {
            if (_hotkeyMap.TryGetValue(id, out var scene))
                ApplySceneSafely(scene);
        };

        // Un seul watcher sur tout le dossier : scenes.json (scènes/raccourcis) ET settings.json
        // (démarrage auto, raccourcis activés/désactivés) doivent recharger l'état à chaud, que
        // le changement vienne de l'éditeur WPF ou d'une modification manuelle du fichier.
        Paths.EnsureDataDir();
        _watcher = new FileSystemWatcher(Paths.DataDir, "*.json") { EnableRaisingEvents = true };
        _watcher.Changed += (_, _) => _reloadDebounce.Start();
        _watcher.Created += (_, _) => _reloadDebounce.Start();
        _watcher.Renamed += (_, _) => _reloadDebounce.Start();
        _reloadDebounce.Tick += (_, _) => { _reloadDebounce.Stop(); ReloadState(); };

        ReloadState();
        // Pas d'application automatique d'une scène au démarrage : ça charge tout le moteur
        // écrans/audio en mémoire en permanence pour ~30 Mo (mesuré), pour un gain nul puisque
        // Windows restaure déjà lui-même la config du jeu d'écrans actif via sa propre base
        // persistante (cf. saveToDatabase dans DisplayEngine). Ctrl+Alt+1 reste la main pour
        // revenir à Bureau à la demande.
    }

    /// <summary>Recharge scènes + réglages, réenregistre les raccourcis, et applique le
    /// démarrage automatique — le process résident est la seule chose qui doit démarrer avec
    /// Windows, donc c'est lui qui possède cette synchronisation, pas la fenêtre du gestionnaire.</summary>
    private void ReloadState()
    {
        _scenes = SceneStore.Load();
        var settings = SettingsStore.Load();

        var exePath = Environment.ProcessPath;
        if (exePath is not null)
            AutoStart.SetEnabled(settings.StartWithWindows, exePath);

        foreach (var id in _hotkeyMap.Keys)
            GlobalHotkey.UnregisterHotKey(_hotkeyWindow.Handle, id);
        _hotkeyMap.Clear();

        if (!settings.HotkeysEnabled) return;

        var nextId = 1;
        foreach (var scene in _scenes)
        {
            if (!HotkeyParser.TryParse(scene.Hotkey, out var mods, out var vk)) continue;
            var id = nextId++;
            if (GlobalHotkey.RegisterHotKey(_hotkeyWindow.Handle, id, mods, vk))
                _hotkeyMap[id] = scene;
        }
    }

    private void ShowMenu()
    {
        // Sans ce SetForegroundWindow, le menu d'une icône de zone de notification ne devient
        // jamais la fenêtre active : Windows ne détecte donc pas un clic ailleurs comme une perte
        // de focus, et le menu ne se referme qu'en cliquant un item. Astuce standard pour les
        // NotifyIcon avec menu personnalisé.
        SetForegroundWindow(_hotkeyWindow.Handle);
        var menu = SceneMenuBuilder.Build(_scenes, ApplySceneSafely, OpenManager, OpenSettings, Quit);
        menu.Show(Cursor.Position);
    }

    /// <summary>Applique la scène, et si la bascule peut laisser sans image, programme un retour
    /// automatique à l'état d'avant, sauf confirmation via la bulle.</summary>
    private void ApplySceneSafely(Scene scene)
    {
        try
        {
            var settings = SettingsStore.Load();
            // Une bascule lancée pendant qu'une autre attend sa confirmation vaut confirmation.
            CancelPendingRevert();
            var applied = SceneEngine.Apply(scene);

            if (settings.ConfirmRiskyScenes && applied.NeedsConfirmation)
            {
                _pendingRevertTo = applied.Before;
                _icon.BalloonTipTitle = "Garder cette configuration ?";
                _icon.BalloonTipText =
                    $"« {scene.Name} » appliquée. Retour automatique à la configuration précédente " +
                    $"dans {settings.ConfirmDelaySeconds} s, sauf clic ici pour garder.";
                _icon.ShowBalloonTip(settings.ConfirmDelaySeconds * 1000);

                _revertTimer = new System.Windows.Forms.Timer { Interval = settings.ConfirmDelaySeconds * 1000 };
                _revertTimer.Tick += (_, _) => RevertPending();
                _revertTimer.Start();
            }
            else if (applied.Notices.Count > 0)
            {
                // Écran manquant ignoré, principal choisi automatiquement... : jamais silencieux,
                // même quand l'application réussit sans déclencher le filet de sécurité.
                _icon.BalloonTipTitle = $"« {scene.Name} » appliquée";
                _icon.BalloonTipText = string.Join(" ", applied.Notices);
                _icon.ShowBalloonTip(4000);
            }
        }
        catch (DisplaySceneException ex)
        {
            _icon.BalloonTipTitle = "Scène impossible à appliquer";
            _icon.BalloonTipText = ex.Message;
            _icon.ShowBalloonTip(4000);
        }
        catch (Exception ex)
        {
            // Erreur inattendue côté Windows/pilote (COM audio, CCD...) : jamais laisser le
            // process résident planter pour une scène ratée, c'est justement lui qui doit
            // rester en vie pour qu'on puisse réessayer ou revenir en arrière.
            _icon.BalloonTipTitle = "Erreur inattendue";
            _icon.BalloonTipText = ex.Message;
            _icon.ShowBalloonTip(4000);
        }
    }

    private void RevertPending()
    {
        var before = _pendingRevertTo;
        CancelPendingRevert();
        if (before is null) return;

        try
        {
            SceneEngine.Restore(before);
        }
        catch (Exception ex)
        {
            _icon.BalloonTipTitle = "Retour impossible";
            _icon.BalloonTipText = ex.Message;
            _icon.ShowBalloonTip(4000);
        }
    }

    private void CancelPendingRevert()
    {
        _revertTimer?.Stop();
        _revertTimer?.Dispose();
        _revertTimer = null;
        _pendingRevertTo = null;
    }

    private void OpenManager() => LaunchOrFocusApp();

    private void OpenSettings() => LaunchOrFocusApp("--settings");

    private void LaunchOrFocusApp(string args = "")
    {
        var existing = Process.GetProcessesByName("DisplayScenes.App").FirstOrDefault();
        if (existing is not null && existing.MainWindowHandle != IntPtr.Zero)
        {
            ShowWindow(existing.MainWindowHandle, SW_RESTORE);
            SetForegroundWindow(existing.MainWindowHandle);
            return;
        }

        var executablePath = FindAppExecutable();
        if (executablePath is null)
        {
            _icon.BalloonTipTitle = "Introuvable";
            _icon.BalloonTipText = "DisplayScenes.App.exe est introuvable à côté de ce programme.";
            _icon.ShowBalloonTip(4000);
            return;
        }
        Process.Start(new ProcessStartInfo(executablePath, args) { UseShellExecute = true });
    }

    private static string? FindAppExecutable()
    {
        var baseDir = AppContext.BaseDirectory;
        var candidates = new[]
        {
            Path.Combine(baseDir, "DisplayScenes.App.exe"),
            Path.Combine(baseDir, "..", "DisplayScenes.App", "DisplayScenes.App.exe"),
            // Confort de développement : retrouve l'App construite à côté dans src\, quelle que
            // soit la configuration (dotnet run depuis Tray, ou exe publié à part).
            Path.Combine(baseDir, "..", "..", "..", "..", "DisplayScenes.App", "bin", "Release", "net8.0-windows", "DisplayScenes.App.exe"),
            Path.Combine(baseDir, "..", "..", "..", "..", "DisplayScenes.App", "bin", "Debug", "net8.0-windows", "DisplayScenes.App.exe"),
        };
        return candidates.Select(Path.GetFullPath).FirstOrDefault(File.Exists);
    }

    private void Quit()
    {
        CancelPendingRevert();
        foreach (var id in _hotkeyMap.Keys)
            GlobalHotkey.UnregisterHotKey(_hotkeyWindow.Handle, id);
        _icon.Visible = false;
        _icon.Dispose();
        _hotkeyWindow.Dispose();
        Application.Exit();
    }
}
