using System.Text.Json;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using SkiaSharp;
using StardewModdingAPI;
using StardewValley;

namespace ValleyFinder;

/// <summary>One picture the player has put somewhere.</summary>
public class Placed
{
    public string File { get; set; } = "";
    /// <summary>On screen: the middle, as a fraction of the screen. In the world: the bottom middle, in world pixels.</summary>
    public float X { get; set; }
    public float Y { get; set; }
    /// <summary>On screen: width in pixels. In the world: width in tiles.</summary>
    public float Size { get; set; }
    public float Opacity { get; set; } = 1f;
    /// <summary>World pictures lie flat and are walked over, unless set to stand up like an object.</summary>
    public bool Standing { get; set; }
    /// <summary>Which map it is on; empty for pictures stuck on the screen.</summary>
    public string Location { get; set; } = "";

    [System.Text.Json.Serialization.JsonIgnore]
    public bool OnScreen => string.IsNullOrEmpty(Location);
}

public class PictureLayout
{
    public List<Placed> Screen { get; set; } = new();
    /// <summary>World pictures are kept per save, outside the save file itself.</summary>
    public Dictionary<string, List<Placed>> Saves { get; set; } = new();
}

/// <summary>A loaded image: one frame, or several for an animated GIF.</summary>
public sealed class Picture : IDisposable
{
    public Texture2D[] Frames;
    public int[] Durations;
    public int Total;

    public int Width => Frames[0].Width;
    public int Height => Frames[0].Height;
    public bool Animated => Frames.Length > 1;

    public Texture2D Frame()
    {
        if (!Animated || Total <= 0) return Frames[0];
        int at = (int)(Environment.TickCount64 % Total);
        for (int i = 0; i < Frames.Length; i++)
        {
            at -= Durations[i];
            if (at < 0) return Frames[i];
        }
        return Frames[0];
    }

    public void Dispose()
    {
        foreach (var frame in Frames) frame.Dispose();
    }
}

/// <summary>
/// The player's own images. They live next to the saves, not inside the mod folder, so updating the mod
/// never removes them. Placing a picture never changes the save file or the game's files.
/// </summary>
public class Pictures
{
    static readonly string[] Types = { ".png", ".jpg", ".jpeg", ".gif", ".bmp", ".webp" };
    const int MaxStill = 1024, MaxAnimated = 360, MaxFrames = 120, ThumbSize = 96;
    const long MaxFileBytes = 40 * 1024 * 1024;

    readonly IMonitor _monitor;
    readonly Dictionary<string, (DateTime Stamp, Picture Picture)> _full = new();
    readonly Dictionary<string, (DateTime Stamp, Picture Picture)> _thumbs = new();
    PictureLayout _layout = new();

    public string Folder { get; private set; }
    string LayoutFile => Path.Combine(Folder, "placed.json");

    public Pictures(IMonitor monitor, string folder)
    {
        _monitor = monitor;
        Use(folder);
    }

    public void Use(string folder)
    {
        Folder = folder;
        _layout = new PictureLayout();
        try
        {
            Directory.CreateDirectory(folder);
            if (System.IO.File.Exists(LayoutFile))
                _layout = JsonSerializer.Deserialize<PictureLayout>(System.IO.File.ReadAllText(LayoutFile)) ?? new PictureLayout();
        }
        catch (Exception ex) { _monitor.Log("Couldn't read your pictures: " + ex.Message, LogLevel.Warn); }
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(Folder);
            System.IO.File.WriteAllText(LayoutFile, JsonSerializer.Serialize(_layout, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch (Exception ex) { _monitor.Log("Couldn't save picture positions: " + ex.Message, LogLevel.Warn); }
    }

    public List<string> Files()
    {
        try
        {
            return Directory.EnumerateFiles(Folder)
                .Where(f => Types.Contains(Path.GetExtension(f).ToLowerInvariant()))
                .Select(Path.GetFileName)
                .OrderBy(f => f, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }
        catch { return new List<string>(); }
    }

    // ---------------------------------------------------------------- what's placed

    public List<Placed> Screen => _layout.Screen;

    public List<Placed> World
    {
        get
        {
            var key = Constants.SaveFolderName;
            if (string.IsNullOrEmpty(key)) return new List<Placed>();
            if (!_layout.Saves.TryGetValue(key, out var list)) _layout.Saves[key] = list = new List<Placed>();
            return list;
        }
    }

    public IEnumerable<Placed> Here()
        => Screen.Concat(World.Where(p => p.Location == Game1.currentLocation?.NameOrUniqueName));

    public void Add(Placed placed)
    {
        (placed.OnScreen ? Screen : World).Add(placed);
        Save();
    }

    public void Remove(Placed placed)
    {
        Screen.Remove(placed);
        World.Remove(placed);
        Save();
    }

    // ---------------------------------------------------------------- loading

    public Picture Get(string file) => Cached(_full, file, false);

    /// <summary>A small first frame for lists, so a folder of big GIFs opens quickly.</summary>
    public Picture Thumb(string file) => Cached(_thumbs, file, true);

    Picture Cached(Dictionary<string, (DateTime Stamp, Picture Picture)> cache, string file, bool thumb)
    {
        // only plain file names, so a hand-edited layout can't point outside the pictures folder
        if (string.IsNullOrEmpty(file) || file != Path.GetFileName(file)) return null;
        var path = Path.Combine(Folder, file);
        if (!System.IO.File.Exists(path)) return null;
        var stamp = System.IO.File.GetLastWriteTimeUtc(path);
        if (cache.TryGetValue(path, out var entry))
        {
            if (entry.Stamp == stamp) return entry.Picture;
            entry.Picture?.Dispose();
        }
        Picture picture = null;
        try { picture = Decode(path, thumb ? ThumbSize : 0); }
        catch (Exception ex) { _monitor.Log($"Couldn't open the picture \"{file}\": {ex.Message}", LogLevel.Warn); }
        cache[path] = (stamp, picture); // a broken file is remembered too, so it isn't retried every frame
        return picture;
    }

    static Picture Decode(string path, int thumb)
    {
        if (new FileInfo(path).Length > MaxFileBytes) throw new InvalidDataException("the file is over 40 MB");
        using var stream = System.IO.File.OpenRead(path);
        using var codec = SKCodec.Create(stream) ?? throw new InvalidDataException("not an image this can read");
        if (codec.Info.Width > 8000 || codec.Info.Height > 8000) throw new InvalidDataException("the image is over 8000 pixels wide or tall");

        var info = new SKImageInfo(codec.Info.Width, codec.Info.Height, SKColorType.Rgba8888, SKAlphaType.Premul);
        var frameInfo = codec.FrameInfo;
        int count = thumb > 0 ? 1 : Math.Max(1, frameInfo?.Length ?? 1);
        int limit = thumb > 0 ? thumb : count > 1 ? MaxAnimated : MaxStill;
        float scale = Math.Min(1f, limit / (float)Math.Max(info.Width, info.Height));
        int width = Math.Max(1, (int)(info.Width * scale)), height = Math.Max(1, (int)(info.Height * scale));

        // very long GIFs keep every Nth frame and hold it for longer
        int step = (count + MaxFrames - 1) / MaxFrames;
        var frames = new List<Texture2D>();
        var durations = new List<int>();
        var decoded = new Dictionary<int, SKBitmap>();
        try
        {
            for (int i = 0; i < count; i++)
            {
                var bitmap = new SKBitmap(info);
                bitmap.Erase(SKColors.Transparent);
                int needs = count > 1 ? frameInfo[i].RequiredFrame : -1;
                SKCodecResult result;
                if (needs >= 0 && decoded.TryGetValue(needs, out var before))
                {
                    // GIF frames often only hold what changed, drawn over an earlier one
                    Buffer(before, bitmap);
                    result = codec.GetPixels(info, bitmap.GetPixels(), new SKCodecOptions(i, needs));
                }
                else result = count > 1
                    ? codec.GetPixels(info, bitmap.GetPixels(), new SKCodecOptions(i))
                    : codec.GetPixels(info, bitmap.GetPixels());
                if (result != SKCodecResult.Success && result != SKCodecResult.IncompleteInput)
                {
                    bitmap.Dispose();
                    if (frames.Count > 0) break;
                    throw new InvalidDataException("couldn't decode it (" + result + ")");
                }
                decoded[i] = bitmap;

                int duration = count > 1 ? Math.Max(frameInfo[i].Duration, 20) : 0;
                if (count > 1 && frameInfo[i].Duration <= 10) duration = 100; // what browsers do with "as fast as possible"
                if (i % step == 0)
                {
                    frames.Add(ToTexture(bitmap, width, height));
                    durations.Add(duration);
                }
                else durations[^1] += duration;

                // only keep what later frames can still build on
                var wanted = count > 1 ? frameInfo.Skip(i + 1).Select(f => f.RequiredFrame).ToHashSet() : new HashSet<int>();
                foreach (var old in decoded.Keys.Where(k => !wanted.Contains(k)).ToList())
                {
                    decoded[old].Dispose();
                    decoded.Remove(old);
                }
            }
        }
        finally
        {
            foreach (var bitmap in decoded.Values) bitmap.Dispose();
        }

        return new Picture { Frames = frames.ToArray(), Durations = durations.ToArray(), Total = durations.Sum() };
    }

    static void Buffer(SKBitmap from, SKBitmap to)
    {
        var bytes = from.Bytes;
        System.Runtime.InteropServices.Marshal.Copy(bytes, 0, to.GetPixels(), bytes.Length);
    }

    static Texture2D ToTexture(SKBitmap bitmap, int width, int height)
    {
        SKBitmap small = null;
        if (width != bitmap.Width || height != bitmap.Height)
            small = bitmap.Resize(new SKImageInfo(width, height, SKColorType.Rgba8888, SKAlphaType.Premul), SKFilterQuality.Medium);
        var source = small ?? bitmap;
        var texture = new Texture2D(Game1.graphics.GraphicsDevice, source.Width, source.Height);
        texture.SetData(source.Bytes);
        small?.Dispose();
        return texture;
    }

    // ---------------------------------------------------------------- drawing

    public void DrawScreen(SpriteBatch b, Placed except = null)
    {
        foreach (var placed in Screen)
        {
            if (placed == except) continue;
            var picture = Get(placed.File);
            if (picture != null) DrawOnScreen(b, picture, placed);
        }
    }

    public static Rectangle ScreenBox(Picture picture, Placed placed)
    {
        int width = (int)placed.Size, height = (int)(placed.Size * picture.Height / picture.Width);
        return new Rectangle((int)(placed.X * Game1.uiViewport.Width) - width / 2, (int)(placed.Y * Game1.uiViewport.Height) - height / 2, width, height);
    }

    public static void DrawOnScreen(SpriteBatch b, Picture picture, Placed placed)
        => b.Draw(picture.Frame(), ScreenBox(picture, placed), Color.White * placed.Opacity);

    // above the ground, soil, paths and rugs; below people, crops and objects
    const float FloorDepth = 0.001f;

    /// <summary>
    /// Drawn into the game's sorted layer. A flat picture sits just above the ground, so everyone walks over it;
    /// a standing one is sorted by its bottom edge, so people pass in front of and behind it.
    /// </summary>
    public void DrawWorld(SpriteBatch b, Placed except = null)
    {
        var here = Game1.currentLocation?.NameOrUniqueName;
        int order = 0;
        foreach (var placed in World)
        {
            order++; // newer flat pictures lie on top of older ones
            if (placed.Location != here || placed == except) continue;
            var picture = Get(placed.File);
            if (picture == null) continue;
            var frame = picture.Frame();
            float scale = placed.Size * 64f / frame.Width;
            b.Draw(frame, Game1.GlobalToLocal(Game1.viewport, new Vector2(placed.X, placed.Y)), null, Color.White * placed.Opacity,
                0f, new Vector2(frame.Width / 2f, frame.Height), scale, SpriteEffects.None,
                placed.Standing ? Math.Max(0f, placed.Y / 10000f) : FloorDepth + order * 0.000001f);
        }
    }
}
