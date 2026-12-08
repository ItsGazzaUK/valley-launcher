using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using StardewModdingAPI;
using StardewModdingAPI.Events;

namespace ValleyFinder;

/// <summary>
/// Recolours Stardew's own menus and HUD by repainting the interface sprites in memory. The game's files are
/// never touched, and "Original" puts everything back. It runs after other mods, so interface packs are
/// recoloured too.
/// </summary>
public class GameTint
{
    // the clock and money box, its buttons, the energy and health bars, and pop-up messages
    static readonly Rectangle[] HudSprites =
    {
        new(333, 431, 71, 43), new(340, 472, 65, 17), new(177, 345, 14, 8), new(383, 493, 11, 14),
        new(256, 408, 24, 56), new(293, 360, 36, 24), new(163, 399, 26, 24)
    };

    // dialogue box edges, portrait panel, title scrolls and the small boxes used by shops and tooltips
    static readonly Rectangle[] UiSprites =
    {
        new(261, 311, 62, 27), new(583, 411, 115, 97), new(324, 281, 27, 17), new(324, 299, 15, 17), new(325, 318, 25, 18),
        new(256, 267, 13, 16), new(384, 396, 15, 15), new(384, 373, 18, 18), new(403, 373, 9, 9), new(403, 383, 6, 6),
        new(432, 439, 9, 9), new(435, 463, 6, 10), new(301, 288, 15, 15)
    };

    // menu tabs carry icons, so only their shared frame and background are repainted
    static readonly Rectangle[] Tabs = Enumerable.Range(0, 8).Select(i => new Rectangle(i * 16, 368, 16, 16)).ToArray();
    static readonly Rectangle[] NewTabs = { new(216, 494, 16, 16), new(257, 246, 16, 16) };
    // the sort and close buttons use the same frame colours as the tabs
    static readonly Rectangle[] Buttons = { new(162, 440, 16, 16), new(337, 494, 12, 12) };

    readonly IModHelper _helper;
    readonly Func<ModConfig> _config;

    public GameTint(IModHelper helper, Func<ModConfig> config)
    {
        _helper = helper;
        _config = config;
        helper.Events.Content.AssetRequested += OnAssetRequested;
    }

    /// <summary>Repaint with the current choices.</summary>
    public void Refresh()
    {
        _helper.GameContent.InvalidateCache("Maps/MenuTiles");
        _helper.GameContent.InvalidateCache("LooseSprites/Cursors");
        _helper.GameContent.InvalidateCache("LooseSprites/Cursors_1_6");
    }

    void OnAssetRequested(object sender, AssetRequestedEventArgs e)
    {
        Color? ui = Choice(_config().GameMenuColour), hud = Choice(_config().GameHudColour);
        var late = AssetEditPriority.Late + 100;

        if (ui != null && e.NameWithoutLocale.IsEquivalentTo("Maps/MenuTiles"))
            e.Edit(asset =>
            {
                var texture = asset.AsImage().Data;
                Paint(texture, texture.Bounds, ui.Value);
            }, late);
        else if ((ui != null || hud != null) && e.NameWithoutLocale.IsEquivalentTo("LooseSprites/Cursors"))
            e.Edit(asset =>
            {
                var texture = asset.AsImage().Data;
                if (ui != null)
                {
                    var frame = PaintFrames(texture, Tabs, 5, ui.Value);
                    foreach (var area in Buttons) Paint(texture, area, ui.Value, frame.Contains);
                    foreach (var area in UiSprites) Paint(texture, area, ui.Value);
                }
                if (hud != null) foreach (var area in HudSprites) Paint(texture, area, hud.Value);
            }, late);
        else if (ui != null && e.NameWithoutLocale.IsEquivalentTo("LooseSprites/Cursors_1_6"))
            e.Edit(asset => PaintFrames(asset.AsImage().Data, NewTabs, 2, ui.Value), late);
    }

    /// <summary>
    /// A pixel that is the same colour in most tiles of a set belongs to the frame, not the icon.
    /// Repaints those and returns the frame's colours.
    /// </summary>
    static HashSet<Color> PaintFrames(Texture2D texture, Rectangle[] tiles, int agree, Color colour)
    {
        var frame = new HashSet<Color>();
        var usable = tiles.Where(t => texture.Bounds.Contains(t)).ToArray();
        if (usable.Length < agree) return frame;
        var data = usable.Select(t =>
        {
            var pixels = new Color[t.Width * t.Height];
            texture.GetData(0, t, pixels, 0, pixels.Length);
            return pixels;
        }).ToArray();

        for (int i = 0; i < data[0].Length; i++)
        {
            var common = data.Select(d => d[i]).GroupBy(c => c).OrderByDescending(g => g.Count()).First();
            if (common.Count() < agree || common.Key.A == 0) continue;
            frame.Add(common.Key);
            var painted = Shade(common.Key, colour);
            foreach (var tile in data)
                if (tile[i] == common.Key) tile[i] = painted;
        }
        for (int i = 0; i < usable.Length; i++) texture.SetData(0, usable[i], data[i], 0, data[i].Length);
        return frame;
    }

    public static Color? Choice(string hex)
        => string.IsNullOrWhiteSpace(hex) ? null : Theme.Parse(hex, Color.Transparent) is var c && c.A > 0 ? c : null;

    static void Paint(Texture2D texture, Rectangle area, Color colour, Func<Color, bool> only = null)
    {
        area = Rectangle.Intersect(area, texture.Bounds);
        if (area.Width <= 0 || area.Height <= 0) return;
        var pixels = new Color[area.Width * area.Height];
        texture.GetData(0, area, pixels, 0, pixels.Length);
        for (int i = 0; i < pixels.Length; i++)
            if (only == null || only(pixels[i])) pixels[i] = Shade(pixels[i], colour);
        texture.SetData(0, area, pixels, 0, pixels.Length);
    }

    /// <summary>
    /// Keeps each pixel's lightness: shadows stay dark, parchment stays pale (so text can still be read),
    /// and the mid-tone wood becomes the chosen colour.
    /// </summary>
    static Color Shade(Color pixel, Color colour)
    {
        if (pixel.A == 0) return pixel;
        float alpha = pixel.A / 255f; // the game stores colours premultiplied by transparency
        float light = Math.Min(1f, (0.299f * pixel.R + 0.587f * pixel.G + 0.114f * pixel.B) / (255f * alpha));
        const float middle = 0.55f;
        var target = colour.ToVector3();
        var result = light <= middle
            ? target * (light / middle)
            : Vector3.Lerp(target, Vector3.One, (light - middle) / (1f - middle));
        result *= alpha;
        return new Color((int)(result.X * 255), (int)(result.Y * 255), (int)(result.Z * 255), pixel.A);
    }
}
