using System.IO;
using System.Text.RegularExpressions;
using Microsoft.Win32;
using Newtonsoft.Json;

namespace ValleyLauncher;

public class Settings
{
    public string GamePath { get; set; } = "";
    public string Theme { get; set; } = "Neon Purple";
    public bool BackupBeforePlay { get; set; } = true;
    public bool CloseAfterPlay { get; set; }
    /// <summary>Left, top, width, height.</summary>
    public double[] Window { get; set; }
    public Dictionary<string, List<string>> Profiles { get; set; } = new();

    // VALLEYLAUNCHER_DATA lets a test copy run without touching the real settings
    public static string DataFolder { get; } =
        Environment.GetEnvironmentVariable("VALLEYLAUNCHER_DATA") is { Length: > 0 } test
            ? test
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ValleyLauncher");

    static string FilePath => Path.Combine(DataFolder, "settings.json");

    public static Settings Load()
    {
        try
        {
            if (File.Exists(FilePath))
                return JsonConvert.DeserializeObject<Settings>(File.ReadAllText(FilePath)) ?? new Settings();
        }
        catch { }
        return new Settings();
    }

    public void Save()
    {
        Directory.CreateDirectory(DataFolder);
        File.WriteAllText(FilePath, JsonConvert.SerializeObject(this, Formatting.Indented));
    }

    /// <summary>Looks through every Steam library, then the usual GOG folder.</summary>
    public static string FindGame()
    {
        var candidates = new List<string>();
        var steam = Registry.CurrentUser.OpenSubKey(@"Software\Valve\Steam")?.GetValue("SteamPath") as string
                    ?? @"C:\Program Files (x86)\Steam";
        var libraries = new List<string> { steam };
        var vdf = Path.Combine(steam, "steamapps", "libraryfolders.vdf");
        if (File.Exists(vdf))
            libraries.AddRange(Regex.Matches(File.ReadAllText(vdf), "\"path\"\\s+\"([^\"]+)\"")
                .Select(m => m.Groups[1].Value.Replace(@"\\", @"\")));
        candidates.AddRange(libraries.Select(l => Path.Combine(l, "steamapps", "common", "Stardew Valley")));
        candidates.Add(@"C:\Program Files (x86)\GOG Galaxy\Games\Stardew Valley");
        return candidates.FirstOrDefault(c => File.Exists(Path.Combine(c, "Stardew Valley.dll"))) ?? "";
    }
}
