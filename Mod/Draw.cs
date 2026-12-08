using System.Globalization;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using StardewValley;

namespace ValleyFinder;

public class Theme
{
    public Color Panel, Accent, Text;

    public static readonly (string Name, string Panel, string Accent, string Text)[] Presets =
    {
        ("Neon Purple", "1A1230", "B061FF", "F4EEFF"),
        ("Farm Wood", "5A3620", "FFC857", "FFF3DC"),
        ("Rose Pink", "FFE3EF", "E0559A", "5A2340"),
        ("Ocean", "0C2436", "3FC1E8", "E6F7FF"),
        ("Forest", "14281C", "7BD66B", "EEF9EA"),
        ("Midnight", "0E0E12", "FF5A5F", "F2F2F2"),
        ("Cloud", "F4F6FA", "3867D6", "1E272E")
    };

    public Color Soft => Color.Lerp(Panel, Text, 0.10f);
    public Color Faded => Color.Lerp(Text, Panel, 0.35f);
    public Color OnAccent => Luma(Accent) > 0.55f ? new Color(20, 16, 28) : Color.White;

    static float Luma(Color c) => (0.299f * c.R + 0.587f * c.G + 0.114f * c.B) / 255f;

    public static Color Parse(string hex, Color fallback)
    {
        hex = (hex ?? "").Trim().TrimStart('#');
        return hex.Length == 6 && uint.TryParse(hex, NumberStyles.HexNumber, null, out var v)
            ? new Color((int)(v >> 16) & 255, (int)(v >> 8) & 255, (int)v & 255)
            : fallback;
    }

    public static string Hex(Color c) => $"{c.R:X2}{c.G:X2}{c.B:X2}";

    public static Theme From(ModConfig config) => new()
    {
        Panel = Parse(config.PanelColour, new Color(26, 18, 48)),
        Accent = Parse(config.AccentColour, new Color(176, 97, 255)),
        Text = Parse(config.TextColour, new Color(244, 238, 255))
    };
}

/// <summary>Flat shapes and safe text, all tinted by the theme.</summary>
public static class Draw
{
    static Texture2D _arrow;
    // the same words are drawn every frame, so work them out once
    static readonly Dictionary<SpriteFont, HashSet<char>> Glyphs = new();
    static readonly Dictionary<(SpriteFont, string), string> Cleaned = new();
    static readonly Dictionary<(string, int, float), string> Fitted = new();
    static readonly Dictionary<(string, int, float), List<string>> Wrapped = new();

    static void Remember<TKey, TValue>(Dictionary<TKey, TValue> cache, TKey key, TValue value)
    {
        if (cache.Count > 800) cache.Clear();
        cache[key] = value;
    }

    public static void Rect(SpriteBatch b, Rectangle r, Color c) => b.Draw(Game1.staminaRect, r, c);

    public static void Border(SpriteBatch b, Rectangle r, Color c, int t)
    {
        Rect(b, new Rectangle(r.X, r.Y, r.Width, t), c);
        Rect(b, new Rectangle(r.X, r.Bottom - t, r.Width, t), c);
        Rect(b, new Rectangle(r.X, r.Y, t, r.Height), c);
        Rect(b, new Rectangle(r.Right - t, r.Y, t, r.Height), c);
    }

    public static void Panel(SpriteBatch b, Rectangle r, Theme theme)
    {
        Rect(b, new Rectangle(r.X + 6, r.Y + 6, r.Width, r.Height), Color.Black * 0.35f);
        Rect(b, r, theme.Panel);
        Border(b, r, theme.Accent, 3);
    }

    /// <summary>The game fonts throw on characters they don't have (emoji, other scripts).</summary>
    public static string Clean(string text, SpriteFont font = null)
    {
        font ??= Game1.smallFont;
        if (string.IsNullOrEmpty(text)) return "";
        if (Cleaned.TryGetValue((font, text), out var done)) return done;
        if (!Glyphs.TryGetValue(font, out var chars)) Glyphs[font] = chars = new HashSet<char>(font.Characters);
        var sb = new System.Text.StringBuilder(text.Length);
        foreach (var c in text)
            sb.Append(c == '\n' || chars.Contains(c) ? c : '?');
        var clean = sb.ToString();
        Remember(Cleaned, (font, text), clean);
        return clean;
    }

    /// <summary>Text cut with "..." to fit one line.</summary>
    public static void Line(SpriteBatch b, string text, Vector2 at, Color colour, int maxWidth, float scale = 1f)
    {
        var font = Game1.smallFont;
        var key = (text ?? "", maxWidth, scale);
        if (!Fitted.TryGetValue(key, out var fit))
        {
            fit = Clean(text);
            if (font.MeasureString(fit).X * scale > maxWidth)
            {
                while (fit.Length > 1 && font.MeasureString(fit + "...").X * scale > maxWidth) fit = fit[..^1];
                fit += "...";
            }
            Remember(Fitted, key, fit);
        }
        b.DrawString(font, fit, at, colour, 0f, Vector2.Zero, scale, SpriteEffects.None, 1f);
    }

    public static List<string> Wrap(string text, int maxWidth, float scale = 1f)
    {
        if (Wrapped.TryGetValue((text ?? "", maxWidth, scale), out var done)) return done;
        var lines = new List<string>();
        var current = "";
        foreach (var word in Clean(text).Split(' '))
        {
            var attempt = current.Length == 0 ? word : current + " " + word;
            if (current.Length > 0 && Game1.smallFont.MeasureString(attempt).X * scale > maxWidth)
            {
                lines.Add(current);
                current = word;
            }
            else current = attempt;
        }
        if (current.Length > 0) lines.Add(current);
        Remember(Wrapped, (text ?? "", maxWidth, scale), lines);
        return lines;
    }

    public static void Button(SpriteBatch b, Rectangle r, string label, Theme theme, bool selected = false, bool enabled = true)
    {
        bool hover = enabled && r.Contains(Game1.getMouseX(), Game1.getMouseY());
        var fill = selected ? theme.Accent : hover ? Color.Lerp(theme.Soft, theme.Accent, 0.35f) : theme.Soft;
        Rect(b, r, fill);
        Border(b, r, selected || hover ? theme.Accent : Color.Lerp(theme.Soft, theme.Accent, 0.4f), 2);
        var text = Clean(label);
        var size = Game1.smallFont.MeasureString(text);
        float scale = Math.Min(1f, (r.Width - 10) / Math.Max(1f, size.X));
        var colour = !enabled ? theme.Faded * 0.5f : selected ? theme.OnAccent : theme.Text;
        b.DrawString(Game1.smallFont, text,
            new Vector2((int)(r.Center.X - size.X * scale / 2), (int)(r.Center.Y - size.Y * scale / 2) + 2),
            colour, 0f, Vector2.Zero, scale, SpriteEffects.None, 1f);
    }

    public static void Item(SpriteBatch b, string itemId, Rectangle box)
    {
        var data = ItemRegistry.GetData(itemId);
        if (data == null) return;
        var source = data.GetSourceRect();
        float scale = Math.Min(box.Width / (float)source.Width, box.Height / (float)source.Height);
        var at = new Vector2(box.Center.X - source.Width * scale / 2, box.Center.Y - source.Height * scale / 2);
        b.Draw(data.GetTexture(), at, source, Color.White, 0f, Vector2.Zero, scale, SpriteEffects.None, 1f);
    }

    public static void Character(SpriteBatch b, NPC npc, Rectangle box)
    {
        var texture = npc?.Sprite?.Texture;
        if (texture == null) return;
        var source = npc.IsVillager ? npc.getMugShotSourceRect() : npc.Sprite.SourceRect;
        float scale = Math.Min(box.Width / (float)source.Width, box.Height / (float)source.Height);
        var at = new Vector2(box.Center.X - source.Width * scale / 2, box.Center.Y - source.Height * scale / 2);
        b.Draw(texture, at, source, Color.White, 0f, Vector2.Zero, scale, SpriteEffects.None, 1f);
    }

    /// <summary>An arrow pointing right at angle 0, built once so it can be tinted any colour.</summary>
    public static void Arrow(SpriteBatch b, Vector2 at, float angle, Color colour, float scale)
    {
        if (_arrow == null || _arrow.IsDisposed)
        {
            const int s = 56;
            var data = new Color[s * s];
            bool Inside(int x, int y)
            {
                int mid = s / 2, dy = Math.Abs(y - mid);
                bool shaft = x >= 4 && x < 28 && dy <= 8;
                bool head = x >= 28 && x < 52 && dy <= (52 - x);
                return shaft || head;
            }
            for (int y = 0; y < s; y++)
                for (int x = 0; x < s; x++)
                {
                    if (!Inside(x, y)) continue;
                    bool edge = !Inside(x - 3, y) || !Inside(x + 3, y) || !Inside(x, y - 3) || !Inside(x, y + 3);
                    data[y * s + x] = edge ? new Color(90, 90, 90) : Color.White;
                }
            _arrow = new Texture2D(Game1.graphics.GraphicsDevice, s, s);
            _arrow.SetData(data);
        }
        b.Draw(_arrow, at, null, colour, angle, new Vector2(28, 28), scale, SpriteEffects.None, 1f);
    }
}
