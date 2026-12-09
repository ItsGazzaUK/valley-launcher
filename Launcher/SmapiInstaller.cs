using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using Newtonsoft.Json.Linq;

namespace ValleyLauncher;

public record SmapiRelease(string Version, string FileName, string Url, long Size, string Sha256);

/// <summary>
/// Installs SMAPI the official way: gets the installer from SMAPI's own GitHub releases (smapi.io links
/// there), checks the file against the fingerprint GitHub publishes for it, and lets that installer do the
/// work. SMAPI is by Pathoschild; the launcher doesn't ship or change it.
/// </summary>
public static class SmapiInstaller
{
    const string LatestUrl = "https://api.github.com/repos/Pathoschild/SMAPI/releases/latest";

    static HttpClient Client()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromMinutes(10) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("ValleyLauncher");
        return client;
    }

    public static async Task<SmapiRelease> Latest()
    {
        using var client = Client();
        return Read(await client.GetStringAsync(LatestUrl));
    }

    /// <summary>Picks the normal installer out of GitHub's description of a release.</summary>
    public static SmapiRelease Read(string releaseJson)
    {
        var release = JObject.Parse(releaseJson);
        foreach (var asset in (JArray)release["assets"])
        {
            string name = asset["name"]?.ToString() ?? "";
            var match = Regex.Match(name, @"^SMAPI-(\d+(?:\.\d+)+)-installer\.zip$");
            if (!match.Success) continue;
            string url = asset["browser_download_url"]?.ToString() ?? "";
            string digest = asset["digest"]?.ToString() ?? "";
            if (!url.StartsWith("https://github.com/Pathoschild/SMAPI/releases/download/", StringComparison.Ordinal))
                throw new InvalidOperationException("The download link isn't from SMAPI's own releases.");
            if (!digest.StartsWith("sha256:", StringComparison.Ordinal))
                throw new InvalidOperationException("GitHub gave no fingerprint for the file, so it can't be checked.");
            return new SmapiRelease(match.Groups[1].Value, name, url, asset["size"].Value<long>(), digest[7..]);
        }
        throw new InvalidOperationException("The latest SMAPI release has no installer download.");
    }

    public static async Task Download(SmapiRelease release, string target, Action<int> progress)
    {
        using var client = Client();
        using var response = await client.GetAsync(release.Url, HttpCompletionOption.ResponseHeadersRead);
        response.EnsureSuccessStatusCode();
        await using var from = await response.Content.ReadAsStreamAsync();
        await using var to = File.Create(target);
        var buffer = new byte[81920];
        long done = 0;
        int read, shown = -1;
        while ((read = await from.ReadAsync(buffer)) > 0)
        {
            await to.WriteAsync(buffer.AsMemory(0, read));
            done += read;
            int percent = (int)Math.Min(100, done * 100 / Math.Max(1, release.Size));
            if (percent != shown) progress?.Invoke(shown = percent);
        }
    }

    public static bool Matches(string file, string sha256)
    {
        using var stream = File.OpenRead(file);
        return Convert.ToHexString(SHA256.HashData(stream)).Equals(sha256, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Unpacks the downloaded installer and runs it on the game folder.</summary>
    public static async Task Run(string zip, string gamePath, string workFolder)
    {
        var unpacked = Path.Combine(workFolder, "installer");
        ZipFile.ExtractToDirectory(zip, unpacked); // refuses entries that would escape the folder
        var program = Directory.EnumerateFiles(unpacked, "SMAPI.Installer.exe", SearchOption.AllDirectories)
            .FirstOrDefault(f => Path.GetFileName(Path.GetDirectoryName(f)).Equals("windows", StringComparison.OrdinalIgnoreCase));
        if (program == null)
            throw new InvalidOperationException("The installer's program is missing. Antivirus software may have removed it.");

        // it clears its own screen, so it needs a real console window
        var start = new ProcessStartInfo(program) { UseShellExecute = true, WorkingDirectory = Path.GetDirectoryName(program) };
        foreach (var argument in new[] { "--install", "--game-path", gamePath, "--no-prompt" }) start.ArgumentList.Add(argument);
        using var process = Process.Start(start) ?? throw new InvalidOperationException("The installer didn't start.");
        await process.WaitForExitAsync();

        if (!File.Exists(Path.Combine(gamePath, "StardewModdingAPI.exe")))
            throw new InvalidOperationException("The installer finished without installing SMAPI.");
    }

    /// <summary>The whole job: download, check, install, tidy up.</summary>
    public static async Task Install(SmapiRelease release, string gamePath, Action<string> status)
    {
        var work = Path.Combine(Path.GetTempPath(), "ValleyLauncher-smapi-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(work);
        try
        {
            var zip = Path.Combine(work, release.FileName);
            await Download(release, zip, percent => status($"Downloading SMAPI {release.Version}... {percent}%"));
            status("Checking the download...");
            if (!Matches(zip, release.Sha256))
                throw new InvalidOperationException("The download doesn't match SMAPI's fingerprint, so it wasn't run. Try again.");
            status($"Installing SMAPI {release.Version}...");
            await Run(zip, gamePath, work);
        }
        finally
        {
            try { Directory.Delete(work, true); } catch (Exception) { /* Windows cleans the temp folder later */ }
        }
    }
}
