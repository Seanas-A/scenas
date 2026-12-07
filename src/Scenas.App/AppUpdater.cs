using System.Reflection;
using Velopack;
using Velopack.Sources;

namespace Scenas.App;

/// <summary>Les mises à jour : cherchées dans les publications GitHub du projet, téléchargées
/// en arrière-plan, installées seulement quand l'utilisateur le demande. Ne fait rien quand
/// l'application n'a pas été installée par son installeur (compilation locale).</summary>
internal sealed class AppUpdater
{
    private const string RepositoryUrl = "https://github.com/Seanas-A/scenas";

    private readonly UpdateManager _manager = new(new GithubSource(RepositoryUrl, accessToken: null, prerelease: false));
    private UpdateInfo? _ready;

    /// <summary>La version en cours d'exécution.</summary>
    public string CurrentVersion =>
        _manager.IsInstalled && _manager.CurrentVersion is { } installed
            ? installed.ToString()
            : (Assembly.GetExecutingAssembly().GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "?").Split('+')[0];

    /// <summary>Cherche une version plus récente et la télécharge. Renvoie son numéro quand elle
    /// est prête à être installée, null s'il n'y a rien de nouveau.</summary>
    public async Task<string?> PrepareAsync()
    {
        if (!_manager.IsInstalled) return null;

        var update = await _manager.CheckForUpdatesAsync();
        if (update is null) return null;

        await _manager.DownloadUpdatesAsync(update);
        _ready = update;
        return update.TargetFullRelease.Version.ToString();
    }

    /// <summary>Installe la version téléchargée et relance l'application.</summary>
    public void InstallAndRestart()
    {
        if (_ready is not null) _manager.ApplyUpdatesAndRestart(_ready);
    }
}
