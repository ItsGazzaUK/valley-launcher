using System.IO;

namespace ValleyLauncher;

public enum FinderState { NotBundled, Missing, Outdated, Current }

/// <summary>
/// The app carries its own copy of the Valley Finder mod, so installing or updating the app also brings
/// the mod up to date. Settings (config.json) are kept, and a mod you switched off stays off.
/// </summary>
public static class FinderInstaller
{
    public const string Id = "GazzaUK.ValleyFinder";
    const string FolderName = "GazzaValleyFinder";

    public static string BundledFolder => Path.Combine(AppContext.BaseDirectory, "bundled", FolderName);

    static Manifest Bundled(string folder)
    {
        var manifest = Path.Combine(folder, "manifest.json");
        return File.Exists(manifest) && File.Exists(Path.Combine(folder, "ValleyFinder.dll")) ? ModLibrary.ReadManifest(manifest) : null;
    }

    public static (FinderState State, string Installed, string Available) Check(ModLibrary library, string bundled)
    {
        var mine = Bundled(bundled);
        var theirs = library.Scan().SelectMany(f => f.Mods).FirstOrDefault(m => m.Id == Id);
        if (mine == null) return (FinderState.NotBundled, theirs?.Version, null);
        if (theirs == null) return (FinderState.Missing, null, mine.Version);
        bool older = System.Version.TryParse(theirs.Version, out var have)
                     && System.Version.TryParse(mine.Version, out var offer) && have < offer;
        return (older ? FinderState.Outdated : FinderState.Current, theirs.Version, mine.Version);
    }

    public static ImportResult Install(ModLibrary library, string bundled)
    {
        var old = library.Scan().FirstOrDefault(f => f.Mods.Any(m => m.Id == Id));
        bool wasOff = old is { Enabled: false };
        var result = library.Import(bundled, _ => true);
        if (result.Installed && wasOff)
        {
            var fresh = library.Scan().FirstOrDefault(f => f.Mods.Any(m => m.Id == Id));
            if (fresh != null) library.SetEnabled(fresh, false);
        }
        return result;
    }
}
