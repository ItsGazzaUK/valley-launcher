using System.IO;
using System.IO.Compression;
using System.Text.RegularExpressions;
using Microsoft.VisualBasic.FileIO;
using Newtonsoft.Json.Linq;

namespace ValleyLauncher;

public record Manifest(string Name, string Version, string Author, string Id, string Description, List<string> Needs);

/// <summary>One folder directly inside Mods. It may hold several mods that were downloaded together.</summary>
public class ModFolder
{
    public string Path;
    public bool Enabled;
    public List<Manifest> Mods = new();
    public List<string> Problems = new();

    public string FolderName => System.IO.Path.GetFileName(Path);
    /// <summary>The folder name without the dot that switches it off.</summary>
    public string Key => FolderName.TrimStart('.');
    public string Name => Mods.Count == 0 ? Key : Mods[0].Name + (Mods.Count > 1 ? $"  (+{Mods.Count - 1} more)" : "");
    public bool BuiltIn => Mods.Any(m => m.Id.StartsWith("SMAPI.", StringComparison.OrdinalIgnoreCase));
    /// <summary>The Valley Finder: the owner's own mod.</summary>
    public bool Mine => Mods.Any(m => m.Id.Equals("GazzaUK.ValleyFinder", StringComparison.OrdinalIgnoreCase));
}

public record ImportResult(string Source, bool Installed, string Message);

/// <summary>
/// Reads and changes the Mods folder. Removed or replaced mods are moved to the backup folder; the only
/// thing that deletes is Delete, which uses the Recycle Bin. A mod is switched off the way SMAPI documents it, with a dot in front of its folder name.
/// </summary>
public class ModLibrary
{
    public string GamePath { get; }
    public string ModsPath => Path.Combine(GamePath, "Mods");
    readonly string _backupRoot;

    public ModLibrary(string gamePath, string backupRoot)
    {
        GamePath = gamePath;
        _backupRoot = backupRoot;
    }

    public bool HasGame => File.Exists(Path.Combine(GamePath, "Stardew Valley.dll"));
    public bool HasSmapi => File.Exists(Path.Combine(GamePath, "StardewModdingAPI.exe"));

    // ---------------------------------------------------------------- reading

    public static Manifest ReadManifest(string file)
    {
        var json = JObject.Parse(File.ReadAllText(file));
        static JToken Get(JToken o, string name) => (o as JObject)?.GetValue(name, StringComparison.OrdinalIgnoreCase);
        string Text(string name) => Get(json, name)?.ToString() ?? "";

        var needs = new List<string>();
        var packFor = Get(Get(json, "ContentPackFor"), "UniqueID")?.ToString();
        if (!string.IsNullOrWhiteSpace(packFor)) needs.Add(packFor.Trim());
        if (Get(json, "Dependencies") is JArray deps)
            foreach (var d in deps)
            {
                var id = Get(d, "UniqueID")?.ToString();
                bool required = Get(d, "IsRequired")?.Value<bool>() ?? true;
                if (required && !string.IsNullOrWhiteSpace(id)) needs.Add(id.Trim());
            }

        var version = Get(json, "Version") is JObject v
            ? $"{Get(v, "MajorVersion")}.{Get(v, "MinorVersion")}.{Get(v, "PatchVersion")}"
            : Text("Version");
        return new Manifest(Text("Name"), version, Text("Author"), Text("UniqueID").Trim(), Text("Description"), needs);
    }

    /// <summary>Finds manifest.json files the way SMAPI does: a folder with one is a mod and isn't searched deeper.</summary>
    static IEnumerable<string> FindManifests(string folder, int depth = 0)
    {
        var manifest = Path.Combine(folder, "manifest.json");
        if (File.Exists(manifest)) { yield return manifest; yield break; }
        if (depth >= 5) yield break;
        foreach (var sub in Directory.EnumerateDirectories(folder))
        {
            var name = Path.GetFileName(sub);
            if (name.StartsWith('.') || name == "__MACOSX") continue;
            foreach (var found in FindManifests(sub, depth + 1)) yield return found;
        }
    }

    static ModFolder Read(string folder)
    {
        var mod = new ModFolder { Path = folder, Enabled = !Path.GetFileName(folder).StartsWith('.') };
        try
        {
            foreach (var file in FindManifests(folder))
            {
                try { mod.Mods.Add(ReadManifest(file)); }
                catch (Exception) { mod.Problems.Add($"Broken manifest.json in \"{Path.GetFileName(Path.GetDirectoryName(file))}\" - SMAPI will skip it"); }
            }
        }
        catch (Exception ex) { mod.Problems.Add("Couldn't read this folder: " + ex.Message); }
        if (mod.Mods.Count == 0 && mod.Problems.Count == 0) mod.Problems.Add("No manifest.json - this isn't a SMAPI mod");
        return mod;
    }

    public List<ModFolder> Scan()
    {
        if (!Directory.Exists(ModsPath)) return new List<ModFolder>();
        var folders = Directory.EnumerateDirectories(ModsPath).Select(Read).ToList();

        var on = new HashSet<string>(folders.Where(f => f.Enabled).SelectMany(f => f.Mods).Select(m => m.Id), StringComparer.OrdinalIgnoreCase);
        var installed = folders.SelectMany(f => f.Mods).ToList();
        foreach (var folder in folders.Where(f => f.Enabled))
            foreach (var need in folder.Mods.SelectMany(m => m.Needs).Distinct(StringComparer.OrdinalIgnoreCase))
                if (!on.Contains(need))
                {
                    var off = installed.FirstOrDefault(m => m.Id.Equals(need, StringComparison.OrdinalIgnoreCase));
                    folder.Problems.Add(off != null ? $"Needs \"{off.Name}\", which is switched off" : $"Needs {need}, which isn't installed");
                }

        foreach (var group in folders.Where(f => f.Enabled).SelectMany(f => f.Mods.Where(m => m.Id != "").Select(m => (f, m)))
                     .GroupBy(p => p.m.Id, StringComparer.OrdinalIgnoreCase).Where(g => g.Count() > 1))
            foreach (var (folder, manifest) in group)
                folder.Problems.Add($"\"{manifest.Name}\" is installed twice");

        return folders.OrderBy(f => f.Name, StringComparer.OrdinalIgnoreCase).ToList();
    }

    /// <summary>The "Skipped mods" list from the last time SMAPI ran.</summary>
    public static List<string> SkippedLastRun(string logFile)
    {
        var list = new List<string>();
        if (!File.Exists(logFile)) return list;
        using var stream = new FileStream(logFile, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        using var reader = new StreamReader(stream);
        var entry = new Regex(@"^\[[^\]]*ERROR SMAPI\]\s+- (.+)$");
        string line;
        while ((line = reader.ReadLine()) != null)
        {
            var m = entry.Match(line);
            if (m.Success && m.Groups[1].Value.Contains(" because ")) list.Add(m.Groups[1].Value);
        }
        return list.Distinct().ToList();
    }

    // ---------------------------------------------------------------- changing

    public void SetEnabled(ModFolder mod, bool enabled)
    {
        if (mod.Enabled == enabled) return;
        var target = Path.Combine(ModsPath, enabled ? mod.Key : "." + mod.Key);
        if (Directory.Exists(target)) throw new IOException($"There is already a folder called \"{Path.GetFileName(target)}\" in Mods.");
        Directory.Move(mod.Path, target);
        mod.Path = target;
        mod.Enabled = enabled;
    }

    /// <summary>Switch on exactly the folders named. SMAPI's own two helper mods are always left on.</summary>
    public List<string> Apply(IEnumerable<string> enabledKeys)
    {
        var wanted = new HashSet<string>(enabledKeys, StringComparer.OrdinalIgnoreCase);
        var errors = new List<string>();
        foreach (var mod in Scan())
        {
            try { SetEnabled(mod, mod.BuiltIn || wanted.Contains(mod.Key)); }
            catch (Exception ex) { errors.Add($"{mod.Name}: {ex.Message}"); }
        }
        return errors;
    }

    /// <summary>
    /// Sends mod folders to the Recycle Bin. SMAPI's helpers, the Valley Finder and anything that isn't a
    /// folder directly inside Mods are refused. Returns what couldn't be deleted.
    /// </summary>
    public List<string> Delete(IEnumerable<ModFolder> mods)
    {
        var errors = new List<string>();
        var root = Path.GetFullPath(ModsPath).TrimEnd('\\');
        foreach (var mod in mods)
        {
            try
            {
                var folder = Path.GetFullPath(mod.Path).TrimEnd('\\');
                if (mod.BuiltIn || mod.Mine || !string.Equals(Path.GetDirectoryName(folder), root, StringComparison.OrdinalIgnoreCase))
                    errors.Add($"{mod.Name}: not one that can be deleted");
                // a shortcut-style folder: take away the link, never what it points at
                else if (new DirectoryInfo(folder).LinkTarget != null) Directory.Delete(folder);
                else FileSystem.DeleteDirectory(folder, UIOption.OnlyErrorDialogs, RecycleOption.SendToRecycleBin, UICancelOption.ThrowException);
            }
            catch (Exception ex) { errors.Add($"{mod.Name}: {ex.Message}"); }
        }
        return errors;
    }

    /// <summary>Moves a folder out of Mods into the backup folder and returns where it went.</summary>
    public string MoveToBackup(string folder, string kind)
    {
        var dir = Path.Combine(_backupRoot, kind, DateTime.Now.ToString("yyyyMMdd-HHmmss-fff"));
        Directory.CreateDirectory(dir);
        var target = Path.Combine(dir, Path.GetFileName(folder).TrimStart('.'));
        try { Directory.Move(folder, target); }
        catch (IOException) when (Path.GetPathRoot(folder) != Path.GetPathRoot(target))
        {
            CopyFolder(folder, target); // Move can't cross drives
            Directory.Delete(folder, true);
        }
        return target;
    }

    static void CopyFolder(string from, string to)
    {
        Directory.CreateDirectory(to);
        foreach (var file in Directory.EnumerateFiles(from))
            File.Copy(file, Path.Combine(to, Path.GetFileName(file)), true);
        foreach (var dir in Directory.EnumerateDirectories(from))
        {
            if (new DirectoryInfo(dir).LinkTarget != null) continue;
            CopyFolder(dir, Path.Combine(to, Path.GetFileName(dir)));
        }
    }

    // ---------------------------------------------------------------- importing

    /// <summary>
    /// What a chosen path contains: a zip or a single mod is itself; a folder full of mods or zips
    /// (such as an old Mods folder) is each of them.
    /// </summary>
    public static List<string> Sources(string path)
    {
        if (File.Exists(path)) return new List<string> { path };
        if (!Directory.Exists(path)) return new List<string>();
        if (File.Exists(Path.Combine(path, "manifest.json"))) return new List<string> { path };
        var list = Directory.EnumerateDirectories(path)
            .Where(d => !Path.GetFileName(d).StartsWith('.') && FindManifests(d).Any()).ToList();
        list.AddRange(Directory.EnumerateFiles(path, "*.zip"));
        return list;
    }

    /// <summary>Copies a mod folder or zip into Mods. The original is left where it was.</summary>
    public ImportResult Import(string source, Func<string, bool> confirmReplace)
    {
        string label = Path.GetFileName(source.TrimEnd('\\', '/'));
        string temp = null;
        try
        {
            var folder = source;
            var folderName = label;
            if (File.Exists(source))
            {
                if (!source.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
                    return new ImportResult(label, false, "Only .zip files or folders can be added. Unpack .rar/.7z first.");
                temp = Path.Combine(Path.GetTempPath(), "ValleyLauncher-" + Guid.NewGuid().ToString("N"));
                ZipFile.ExtractToDirectory(source, temp); // refuses entries that would escape the folder
                folder = temp;
                folderName = Path.GetFileNameWithoutExtension(source);
                var dirs = Directory.GetDirectories(temp).Where(d => Path.GetFileName(d) != "__MACOSX").ToArray();
                if (dirs.Length == 1 && Directory.GetFiles(temp).Length == 0)
                {
                    folder = dirs[0];
                    folderName = Path.GetFileName(dirs[0]);
                }
            }

            var full = Path.GetFullPath(folder).TrimEnd('\\') + "\\";
            var mods = Path.GetFullPath(ModsPath).TrimEnd('\\') + "\\";
            if (full.StartsWith(mods, StringComparison.OrdinalIgnoreCase) || mods.StartsWith(full, StringComparison.OrdinalIgnoreCase))
                return new ImportResult(label, false, "That's already in your Mods folder.");

            var incoming = Read(folder);
            if (incoming.Mods.Count == 0)
                return new ImportResult(label, false, "No readable manifest.json inside, so it isn't a SMAPI mod.");

            var ids = new HashSet<string>(incoming.Mods.Select(m => m.Id).Where(i => i != ""), StringComparer.OrdinalIgnoreCase);
            var clashes = Scan().Where(f => f.Mods.Any(m => ids.Contains(m.Id))).ToList();
            folderName = folderName.TrimStart('.');
            if (clashes.Count > 0)
            {
                var have = clashes.SelectMany(f => f.Mods).Where(m => ids.Contains(m.Id)).ToList();
                if (incoming.Mods.All(n => have.Any(h => h.Id.Equals(n.Id, StringComparison.OrdinalIgnoreCase) && h.Version == n.Version)))
                    return new ImportResult(label, false, "Already installed (same version).");
                var question = $"{incoming.Mods[0].Name} {incoming.Mods[0].Version} is already installed as {have[0].Version}.\n\nReplace it? The old copy is kept in the backup folder.";
                if (!confirmReplace(question)) return new ImportResult(label, false, "Kept the version you had.");
            }
            else if (Directory.Exists(Path.Combine(ModsPath, folderName)) || Directory.Exists(Path.Combine(ModsPath, "." + folderName)))
                return new ImportResult(label, false, $"A different folder called \"{folderName}\" is already in Mods.");

            // copy next to the destination first, so a failed copy never leaves half a mod switched on
            Directory.CreateDirectory(ModsPath);
            var staging = Path.Combine(ModsPath, ".importing-" + Guid.NewGuid().ToString("N"));
            CopyFolder(folder, staging);

            var old = clashes.Select(c => MoveToBackup(c.Path, "replaced")).ToList();
            var destination = Path.Combine(ModsPath, folderName);
            for (int i = 2; Directory.Exists(destination); i++) destination = Path.Combine(ModsPath, $"{folderName} {i}");
            Directory.Move(staging, destination);
            KeepSettings(old, destination);

            return new ImportResult(label, true, clashes.Count > 0 ? "Updated." : "Added.");
        }
        catch (Exception ex)
        {
            return new ImportResult(label, false, "Failed: " + ex.Message);
        }
        finally
        {
            if (temp != null && Directory.Exists(temp))
                try { Directory.Delete(temp, true); } catch { }
        }
    }

    /// <summary>An update shouldn't reset a mod's settings, so carry config.json over.</summary>
    static void KeepSettings(List<string> oldFolders, string newFolder)
    {
        var fresh = FindManifests(newFolder).ToList();
        foreach (var old in oldFolders)
            foreach (var manifest in FindManifests(old))
            {
                var config = Path.Combine(Path.GetDirectoryName(manifest), "config.json");
                if (!File.Exists(config)) continue;
                try
                {
                    var id = ReadManifest(manifest).Id;
                    var match = fresh.FirstOrDefault(f => ReadManifest(f).Id.Equals(id, StringComparison.OrdinalIgnoreCase));
                    if (match != null) File.Copy(config, Path.Combine(Path.GetDirectoryName(match), "config.json"), true);
                }
                catch { }
            }
    }

    // ---------------------------------------------------------------- pictures for the game

    static readonly string[] PictureTypes = { ".png", ".jpg", ".jpeg", ".gif", ".bmp", ".webp" };

    public static bool IsPicture(string path)
        => File.Exists(path) && PictureTypes.Contains(Path.GetExtension(path).ToLowerInvariant());

    /// <summary>Copies images into the Valley Finder's pictures folder. Existing files are never overwritten.</summary>
    public static (int Added, int AlreadyThere) AddPictures(IEnumerable<string> files, string folder)
    {
        Directory.CreateDirectory(folder);
        int added = 0, there = 0;
        foreach (var file in files.Where(IsPicture))
        {
            var name = Path.GetFileNameWithoutExtension(file);
            var type = Path.GetExtension(file);
            var target = Path.Combine(folder, name + type);
            for (int i = 2; File.Exists(target) && !SameBytes(file, target); i++) target = Path.Combine(folder, $"{name} {i}{type}");
            if (File.Exists(target)) { there++; continue; }
            File.Copy(file, target);
            added++;
        }
        return (added, there);
    }

    static bool SameBytes(string a, string b)
        => new FileInfo(a).Length == new FileInfo(b).Length && File.ReadAllBytes(a).AsSpan().SequenceEqual(File.ReadAllBytes(b));

    // ---------------------------------------------------------------- extras

    /// <summary>The Valley Finder's settings file, wherever the mod is installed.</summary>
    public string FinderConfig()
    {
        foreach (var folder in Scan())
        {
            try
            {
                foreach (var manifest in FindManifests(folder.Path))
                    if (ReadManifest(manifest).Id == "GazzaUK.ValleyFinder")
                        return Path.Combine(Path.GetDirectoryName(manifest), "config.json");
            }
            catch { }
        }
        return null;
    }

    public static string ReadChannel(string config)
    {
        try { return config != null && File.Exists(config) ? JObject.Parse(File.ReadAllText(config))["TwitchChannel"]?.ToString() ?? "" : ""; }
        catch { return ""; }
    }

    public static void WriteChannel(string config, string channel)
    {
        JObject json;
        try { json = File.Exists(config) ? JObject.Parse(File.ReadAllText(config)) : new JObject(); }
        catch { json = new JObject(); }
        json["TwitchChannel"] = channel;
        File.WriteAllText(config, json.ToString());
    }

    /// <summary>Zips the saves folder and keeps the newest few.</summary>
    public static string BackupSaves(string savesFolder, string backupFolder, int keep = 10)
    {
        if (!Directory.Exists(savesFolder) || !Directory.EnumerateDirectories(savesFolder).Any()) return null;
        Directory.CreateDirectory(backupFolder);
        var file = Path.Combine(backupFolder, $"saves-{DateTime.Now:yyyyMMdd-HHmmss}.zip");
        if (!File.Exists(file)) ZipFile.CreateFromDirectory(savesFolder, file);
        foreach (var old in Directory.GetFiles(backupFolder, "saves-*.zip").OrderByDescending(f => f).Skip(keep))
            File.Delete(old);
        return file;
    }
}
