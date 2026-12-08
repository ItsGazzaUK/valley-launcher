using Velopack;
using Velopack.Sources;

namespace ValleyLauncher;

/// <summary>Checks the public releases page for a newer version and updates the installed app in place.</summary>
public class Updater
{
    public const string ReleasesUrl = "https://github.com/ItsGazzaUK/valley-launcher-releases";

    // first the latest release's files straight from github.com (no hourly limit), then GitHub's API as a fallback
    readonly List<UpdateManager> _managers = new();
    UpdateManager _active;
    UpdateInfo _pending;

    public Updater()
    {
#if SELFTEST
        var feed = Environment.GetEnvironmentVariable("VALLEYLAUNCHER_FEED");
        if (!string.IsNullOrEmpty(feed))
        {
            _managers.Add(new UpdateManager(new SimpleFileSource(new System.IO.DirectoryInfo(feed))));
            return;
        }
#endif
        _managers.Add(new UpdateManager(new SimpleWebSource(ReleasesUrl + "/releases/latest/download/")));
        _managers.Add(new UpdateManager(new GithubSource(ReleasesUrl, null, false)));
    }

    /// <summary>False for a copy run straight from a folder, which can't update itself.</summary>
    public bool Installed => _managers[0].IsInstalled;

    public string Version => _managers[0].CurrentVersion?.ToString()
        ?? System.Reflection.Assembly.GetExecutingAssembly().GetName().Version?.ToString(3) ?? "?";

    public string PendingVersion => _pending?.TargetFullRelease?.Version?.ToString();

    /// <summary>Returns a short sentence for the screen.</summary>
    public async Task<string> CheckAsync()
    {
        if (!Installed) return "Updates work in the installed version (run Setup.exe once).";
        string why = "unknown error";
        foreach (var manager in _managers)
        {
            try
            {
                _pending = await manager.CheckForUpdatesAsync();
                _active = manager;
                return _pending == null ? "You're up to date." : $"Version {PendingVersion} is available.";
            }
            catch (Exception ex) { why = ex.Message; }
        }
        return "Couldn't check for updates: " + why;
    }

    /// <summary>Downloads the update, closes the app, installs it and starts the new version.</summary>
    public async Task InstallAsync(Action<int> progress)
    {
        if (_pending == null || _active == null) return;
        await _active.DownloadUpdatesAsync(_pending, progress);
        _active.ApplyUpdatesAndRestart(_pending);
    }
}
