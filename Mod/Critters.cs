using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using StardewValley;
using StardewValley.TokenizableStrings;

namespace ValleyFinder;

public enum CritterShape { Sheet, Junimo, Slime }

/// <summary>An animal the mod can draw: ridden in place of the horse, or following the farmer.</summary>
public record CritterKind(string Id, string Name, string Texture, int Width, int Height, bool FlipLeft, CritterShape Shape, Color Tint);

/// <summary>
/// The list of animals (including ones other mods add) and how to draw them. Nothing here is a real
/// game character, so none of it is ever written to the save.
/// </summary>
public static class Critters
{
    static List<CritterKind> _all;

    /// <summary>Called when a save loads, because mods can add animals.</summary>
    public static void Reset() => _all = null;

    public static List<CritterKind> All
    {
        get
        {
            if (_all != null) return _all;
            _all = new List<CritterKind>
            {
                new("Junimo", "Junimo", "Characters\\Junimo", 16, 16, true, CritterShape.Junimo, new Color(120, 220, 70)),
                new("PinkJunimo", "Pink Junimo", "Characters\\Junimo", 16, 16, true, CritterShape.Junimo, new Color(255, 130, 200)),
                new("Slime", "Slime", "Characters\\Monsters\\Green Slime", 16, 24, false, CritterShape.Slime, new Color(80, 230, 90)),
                new("PinkSlime", "Pink slime", "Characters\\Monsters\\Green Slime", 16, 24, false, CritterShape.Slime, new Color(255, 120, 190)),
                new("Cat", "Cat", "Animals\\cat", 32, 32, true, CritterShape.Sheet, Color.White),
                new("Dog", "Dog", "Animals\\dog", 32, 32, true, CritterShape.Sheet, Color.White)
            };
            foreach (var (id, data) in Game1.farmAnimalData)
                _all.Add(new CritterKind("Farm:" + id, TokenParser.ParseText(data.DisplayName) is { Length: > 0 } name ? Named(id, name) : id,
                    data.Texture, data.SpriteWidth, data.SpriteHeight, data.UseFlippedRightForLeft, CritterShape.Sheet, Color.White));
            _all = _all.Where(k => Game1.content.DoesAssetExist<Texture2D>(k.Texture)).ToList();
            return _all;
        }
    }

    // "White Chicken" and "Brown Chicken" are both just "Chicken" in the game's own words
    static string Named(string id, string name) => id.EndsWith(name, StringComparison.OrdinalIgnoreCase) ? id : name;

    static readonly Dictionary<string, int> _heights = new();

    /// <summary>How many rows of its picture the animal really fills, from the top of its head to its feet.</summary>
    public static int TallOf(CritterKind kind)
    {
        if (_heights.TryGetValue(kind.Texture, out int known)) return known;
        var pixels = new Color[kind.Width * kind.Height];
        Load(kind).GetData(0, new Rectangle(0, 0, kind.Width, kind.Height), pixels, 0, pixels.Length);
        int top = Array.FindIndex(pixels, p => p.A > 0);
        int feet = kind.Shape == CritterShape.Slime ? (int)(kind.Height * 0.85f) : kind.Height;
        return _heights[kind.Texture] = top < 0 ? kind.Height : Math.Max(1, feet - top / kind.Width);
    }

    public static CritterKind Find(string id) => string.IsNullOrEmpty(id) ? null : All.FirstOrDefault(k => k.Id == id);

    static Texture2D Load(CritterKind kind) => Game1.content.Load<Texture2D>(kind.Texture);

    /// <param name="feet">Where it stands, in world pixels.</param>
    /// <param name="facing">0 up, 1 right, 2 down, 3 left.</param>
    public static void Draw(SpriteBatch b, CritterKind kind, Vector2 feet, int facing, bool moving, float size, float layer, int? pose = null)
    {
        var texture = Load(kind);
        float scale = 4f * size;
        var at = Game1.GlobalToLocal(Game1.viewport, feet);
        int step = moving ? (int)(Game1.currentGameTime.TotalGameTime.TotalMilliseconds / 120) % 4 : 0;
        var effects = SpriteEffects.None;
        int frame;

        // rows are down, right, up, left
        int row = facing switch { 1 => 1, 0 => 2, 3 => 3, _ => 0 };
        if (row == 3 && kind.FlipLeft) { row = 1; effects = SpriteEffects.FlipHorizontally; }
        if (kind.Shape == CritterShape.Junimo) frame = row * 16 + step;
        else if (kind.Shape == CritterShape.Slime) { frame = (int)(Game1.currentGameTime.TotalGameTime.TotalMilliseconds / 160) % 4; effects = SpriteEffects.None; }
        else frame = row * 4 + step;

        // a particular picture, such as asleep, instead of walking or standing
        if (pose is { } still) { frame = still; effects = SpriteEffects.None; }
        int columns = Math.Max(1, texture.Width / kind.Width);
        var source = new Rectangle(frame % columns * kind.Width, frame / columns * kind.Height, kind.Width, kind.Height);
        if (source.Bottom > texture.Height) source.Y = 0;
        // slimes leave some empty space under their feet
        float feetRow = kind.Shape == CritterShape.Slime ? kind.Height * 0.85f : kind.Height;
        var origin = new Vector2(kind.Width / 2f, feetRow);

        var shadow = Game1.shadowTexture.Bounds;
        b.Draw(Game1.shadowTexture, at, shadow, Color.White * 0.6f, 0f, new Vector2(shadow.Center.X, shadow.Center.Y),
            Math.Max(2f, kind.Width * scale / 24f), SpriteEffects.None, Math.Max(0f, layer - 0.001f));
        b.Draw(texture, at, source, kind.Tint, 0f, origin, scale, effects, layer);

        if (kind.Shape == CritterShape.Slime && facing != 0)
            b.Draw(texture, at, new Rectangle(32, 120, 16, 24), Color.White, 0f, new Vector2(8f, 24f * 0.85f), scale, SpriteEffects.None, layer + 0.00001f);
    }

    /// <summary>A still picture of it for the menu.</summary>
    public static void DrawIcon(SpriteBatch b, CritterKind kind, Rectangle box)
    {
        var texture = Load(kind);
        float scale = Math.Min(box.Width / (float)kind.Width, box.Height / (float)kind.Height);
        var at = new Vector2(box.Center.X - kind.Width * scale / 2f, box.Center.Y - kind.Height * scale / 2f);
        b.Draw(texture, at, new Rectangle(0, 0, kind.Width, kind.Height), kind.Tint, 0f, Vector2.Zero, scale, SpriteEffects.None, 1f);
        if (kind.Shape == CritterShape.Slime)
            b.Draw(texture, at, new Rectangle(32, 120, 16, 24), Color.White, 0f, Vector2.Zero, scale, SpriteEffects.None, 1f);
    }
}
