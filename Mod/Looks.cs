using HarmonyLib;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using StardewValley;

namespace ValleyFinder;

/// <summary>
/// Be anything, wear anything and resize. All of it is only how things are drawn: the farmer
/// underneath is unchanged, and nothing here uses up or creates an item.
/// </summary>
public class Looks
{
    const string FormKey = "GazzaUK.ValleyFinder/Form", WearKey = "GazzaUK.ValleyFinder/Wear", SizeKey = "GazzaUK.ValleyFinder/Size/";

    public static readonly (string Name, float Value)[] Sizes = { ("Tiny", 0.5f), ("Small", 0.75f), ("Normal", 1f), ("Big", 1.5f), ("Giant", 2.25f) };
    public static readonly (string Id, string Name)[] SizeOf = { ("Me", "Me"), ("Pet", "My pet"), ("Mount", "My mount"), ("Villagers", "Villagers") };

    // where the farmer is painted inside the private picture used for resizing
    static readonly Vector2 PaintAt = new(96f, 144f), PaintFeet = new(128f, 176f);

    static RenderTarget2D _picture;
    static bool _painting, _ready;

    static Farmer Me => Game1.player;

    public Looks(string modId, Action<string> warn)
    {
        try
        {
            var harmony = new Harmony(modId);
            var body = typeof(FarmerRenderer).GetMethods().Single(m => m.Name == nameof(FarmerRenderer.draw) && m.GetParameters().Length == 12);
            harmony.Patch(body, prefix: new HarmonyMethod(typeof(Looks), nameof(DrawBody)));
            harmony.Patch(AccessTools.Method(typeof(Farmer), nameof(Farmer.draw), new[] { typeof(SpriteBatch) }),
                postfix: new HarmonyMethod(typeof(Looks), nameof(DrawWorn)));
        }
        catch (Exception ex) { warn("Be, wear and resize couldn't be set up: " + ex.Message); }
    }

    // ---------------------------------------------------------------- choices, kept in the save

    static string Read(string key) => Me.modData.TryGetValue(key, out var value) ? value : "";

    static void Write(string key, string value)
    {
        if (string.IsNullOrEmpty(value)) Me.modData.Remove(key);
        else Me.modData[key] = value;
    }

    /// <summary>The animal the farmer looks like, or "" for themselves.</summary>
    public static string Form { get => Read(FormKey); set => Write(FormKey, value); }

    /// <summary>The item worn on the head, or "" for nothing.</summary>
    public static string Worn { get => Read(WearKey); set => Write(WearKey, value); }

    public static int SizeChoice(string who) => int.TryParse(Read(SizeKey + who), out int i) && i >= 0 && i < Sizes.Length ? i : 2;

    public static void SetSize(string who, int choice) => Write(SizeKey + who, choice == 2 ? "" : choice.ToString());

    public static float Size(string who) => Sizes[SizeChoice(who)].Value;

    // ---------------------------------------------------------------- drawing

    /// <summary>
    /// For a resized farmer: paint them at normal size into a picture of their own, which is then drawn
    /// bigger or smaller. Called between frames, never while the world is being drawn.
    /// </summary>
    public void Prepare()
    {
        _ready = false;
        if (Game1.eventUp || Form != "" || Size("Me") == 1f) return;
        var device = Game1.graphics.GraphicsDevice;
        if (_picture == null || _picture.IsDisposed) _picture = new RenderTarget2D(device, 256, 224);
        using var batch = new SpriteBatch(device);
        var previous = device.GetRenderTargets();
        device.SetRenderTarget(_picture);
        device.Clear(Color.Transparent);
        batch.Begin(SpriteSortMode.FrontToBack, BlendState.AlphaBlend, SamplerState.PointClamp);
        _painting = true;
        try
        {
            var origin = new Vector2(Me.xOffset, (Me.yOffset + 128f - Me.GetBoundingBox().Height / 2) / 4f + 4f);
            Me.FarmerRenderer.draw(batch, Me.FarmerSprite, Me.FarmerSprite.SourceRect, PaintAt, origin, 0.5f, Color.White, Me.rotation, Me);
            _ready = true;
        }
        finally
        {
            _painting = false;
            batch.End();
            device.SetRenderTargets(previous);
        }
    }

    static bool DrawBody(FarmerRenderer __instance, SpriteBatch b, Vector2 position, float layerDepth, Color overrideColor, Farmer who)
    {
        // menus, cutscenes and other players show the farmer as they are
        if (_painting || who != Game1.player || __instance != who.FarmerRenderer || FarmerRenderer.isDrawingForUI || Game1.eventUp) return true;
        var feet = position + new Vector2(32f, 32f);
        if (Critters.Find(Form) is { } form)
        {
            float size = Size("Me") * (form.Width <= 16 ? 1.5f : 1f);
            Critters.Draw(b, form, feet + new Vector2(Game1.viewport.X, Game1.viewport.Y), who.FacingDirection, who.isMoving(), size, layerDepth);
            return false;
        }
        if (!_ready || Size("Me") == 1f) return true;
        b.Draw(_picture, feet, null, overrideColor, 0f, PaintFeet, Size("Me"), SpriteEffects.None, layerDepth);
        return false;
    }

    static void DrawWorn(Farmer __instance, SpriteBatch b)
    {
        if (__instance != Game1.player || Worn == "" || Game1.eventUp) return;
        var data = ItemRegistry.GetData(Worn);
        if (data == null) return;
        float size = Size("Me");
        var form = Critters.Find(Form);
        float height = form == null ? 128f * size : Critters.TallOf(form) * 4f * size * (form.Width <= 16 ? 1.5f : 1f);
        var local = __instance.getLocalPosition(Game1.viewport);
        var source = data.GetSourceRect();
        // sits on top of the head, whatever its size
        var at = new Vector2(local.X + 32f, local.Y + 32f - height + 26f * size);
        b.Draw(data.GetTexture(), at, source, Color.White, 0f, new Vector2(source.Width / 2f, source.Height), 3.5f * size, SpriteEffects.None,
            Math.Min(1f, __instance.getDrawLayer() + 0.002f));
    }
}
