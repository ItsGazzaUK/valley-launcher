using HarmonyLib;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using StardewModdingAPI;
using StardewValley;
using StardewValley.Locations;
using StardewValley.Objects;
using StardewValley.TerrainFeatures;
using StardewValley.Tools;
using SObject = StardewValley.Object;

namespace ValleyFinder;

/// <summary>
/// Put things down on any spot and pick them up again from any distance.
/// Furniture, chests, machines, fences, paths and the like become real placed objects.
/// Anything the game can't set down (fish, gems, food, hats...) lies on the ground as a decoration,
/// held in a storage of the farm's own until it is taken back.
/// </summary>
public class PlaceAnywhere
{
    const string DecorId = "GazzaUK.ValleyFinder_Decor", AtKey = "GazzaUK.ValleyFinder/At", PlacedKey = "GazzaUK.ValleyFinder/Placed/";

    /// <summary>Things that need the game's own rules (they grow, explode or need water or a tree).</summary>
    static readonly HashSet<string> LeftToGame = new()
    {
        "(O)286", "(O)287", "(O)288", "(O)893", "(O)894", "(O)895", "(O)TentKit", "(O)710",
        "(O)297", "(O)BlueGrassStarter", "(O)419", "(O)805"
    };

    static PlaceAnywhere _instance;

    public bool Active { get; private set; }

    static Farmer Me => Game1.player;

    public PlaceAnywhere(string modId, Action<string> warn)
    {
        _instance = this;
        try
        {
            var harmony = new Harmony(modId);
            harmony.Patch(AccessTools.Method(typeof(SObject), nameof(SObject.drawPlacementBounds)),
                prefix: new HarmonyMethod(typeof(PlaceAnywhere), nameof(HideGamePreview)));
            harmony.Patch(AccessTools.Method(typeof(GameLocation), "checkDestroyItem"),
                prefix: new HarmonyMethod(typeof(PlaceAnywhere), nameof(KeepPlaced)));
        }
        catch (Exception ex) { warn("Place anywhere couldn't protect placed things: " + ex.Message); }
    }

    // ---------------------------------------------------------------- the two changes to the game

    // the game's red squares would be wrong while anything can go anywhere
    static bool HideGamePreview(SObject __instance) => !(_instance.Active && Handles(__instance));

    // villagers smash whatever is in their way; leave what was put down here alone
    static bool KeepPlaced(GameLocation __instance, SObject o, Vector2 tilePositionToTry, ref bool __result)
    {
        if (o == null || !__instance.modData.TryGetValue(Key(tilePositionToTry), out var id) || id != o.QualifiedItemId) return true;
        __result = false;
        return false;
    }

    static string Key(Vector2 tile) => $"{PlacedKey}{(int)tile.X},{(int)tile.Y}";

    // ---------------------------------------------------------------- on and off

    public void Toggle()
    {
        if (!Active && !AllowedHere(Game1.currentLocation))
        {
            Game1.showRedMessage("Not in here - this place gets rebuilt, so things would be lost.");
            return;
        }
        Active = !Active;
        Game1.playSound(Active ? "bigSelect" : "bigDeSelect");
    }

    public void Off() => Active = false;

    /// <summary>The mines, volcano and temporary maps are thrown away, along with anything left in them.</summary>
    public static bool AllowedHere(GameLocation location)
        => location != null && location is not MineShaft && location is not VolcanoDungeon && !location.IsTemporary
           && !Game1.eventUp && !Game1.isFestival() && !Utility.isPlacementForbiddenHere(location);

    // ---------------------------------------------------------------- what goes how

    /// <summary>Whether a left click with this in hand is ours to deal with.</summary>
    public static bool Handles(Item item)
    {
        if (item == null || item is Tool || item is Wallpaper || LeftToGame.Contains(item.QualifiedItemId)) return false;
        // seeds, saplings and fertiliser are planting, not placing
        return !(item is SObject o && o is not Furniture && !o.bigCraftable.Value && (o.Category is -74 or -19 || o.IsTapper()));
    }

    static bool IsReal(Item item) => item is Furniture || item is SObject o && (o.bigCraftable.Value || o.isPlaceable());

    static bool IsRug(Furniture f) => f.furniture_type.Value == 12;

    static Vector2 Middle(Vector2 tile) => tile * 64f + new Vector2(32f, 32f);

    static Furniture FurnitureAt(GameLocation location, Vector2 tile, bool rugs)
    {
        var point = Middle(tile).ToPoint();
        for (int i = location.furniture.Count - 1; i >= 0; i--)
        {
            var f = location.furniture[i];
            if (IsRug(f) == rugs && f.GetBoundingBox().Contains(point)) return f;
        }
        return null;
    }

    /// <summary>Holding something small over an empty table: the game puts it on the table.</summary>
    static bool ForATable(GameLocation location, Vector2 tile, Item item)
        => item is SObject o && o is not Furniture && !o.bigCraftable.Value
           && FurnitureAt(location, tile, false) is { } f && f.furniture_type.Value is 5 or 11 && f.heldObject.Value == null;

    // ---------------------------------------------------------------- putting down

    static bool IsFree(GameLocation location, Vector2 tile, Item item)
    {
        if (item is Furniture furniture)
            return !location.furniture.Any(f => f.TileLocation == tile && IsRug(f) == IsRug(furniture));
        if (!IsReal(item)) return Decorations(location).All(d => d.Tile != tile);
        if (item is SObject o && o.IsFloorPathItem()) return !location.terrainFeatures.ContainsKey(tile);
        return !location.objects.ContainsKey(tile);
    }

    /// <summary>Put one of what's in hand on this tile. Returns why it couldn't, or null.</summary>
    public string Put(Vector2 tile)
    {
        var location = Game1.currentLocation;
        var item = Me.CurrentItem;
        if (!AllowedHere(location)) return "Not in here - this place gets rebuilt, so things would be lost.";
        if (!Handles(item)) return "That one goes down the normal way.";
        if (!IsFree(location, tile, item)) return "There's already something on that spot.";
        int x = (int)tile.X * 64, y = (int)tile.Y * 64;

        if (item is Furniture furniture)
        {
            var piece = furniture.Stack > 1 ? (Furniture)furniture.getOne() : furniture;
            UseOne(item);
            piece.Stack = 1;
            if (piece.TileLocation != tile) piece.TileLocation = tile;
            else piece.RecalculateBoundingBox();
            location.furniture.Add(piece);
            location.playSound("woodyStep");
        }
        else if (IsReal(item))
        {
            if (!((SObject)item).placementAction(location, x, y, Me)) return "The game won't let that one go there.";
            if (location.objects.TryGetValue(tile, out var placed)) location.modData[Key(tile)] = placed.QualifiedItemId;
            UseOne(item);
        }
        else
        {
            // the thing itself when it's the only one, so nothing about it is lost
            var one = item.Stack > 1 ? item.getOne() : item;
            UseOne(item);
            one.Stack = 1;
            one.modData[AtKey] = $"{location.NameOrUniqueName}|{(int)tile.X}|{(int)tile.Y}";
            Me.team.GetOrCreateGlobalInventory(DecorId).Add(one);
            location.playSound("woodyStep");
        }
        return null;
    }

    static void UseOne(Item item)
    {
        if (item.Stack > 1) item.Stack--;
        else Me.removeItemFromInventory(item);
    }

    // ---------------------------------------------------------------- taking back

    static bool Pickable(SObject o)
        => !o.IsSpawnedObject && !o.IsBreakableStone() && !o.IsWeeds() && !o.IsTwig() && !o.IsTapper() && o is not Mannequin
           && o.QualifiedItemId != "(O)710" && (o.bigCraftable.Value || o is Fence || o.isPlaceable());

    static string Busy(SObject o)
    {
        if (o is Chest chest) return chest.isEmpty() ? null : "Empty the chest first.";
        if (o is IndoorPot pot) return pot.hoeDirt.Value.crop == null && pot.bush.Value == null ? null : "Something's planted in that.";
        if (o.heldObject.Value is Chest inside) return inside.isEmpty() ? null : "Empty it first.";
        return o.heldObject.Value == null ? null : "Take out what's in it first.";
    }

    static bool GiveBack(Item item, Action remove)
    {
        if (!Me.couldInventoryAcceptThisItem(item)) return false;
        remove();
        Me.addItemToInventory(item);
        Game1.playSound("coin");
        return true;
    }

    const string Full = "Your backpack is full.";

    /// <summary>Pick up what's on this tile. Returns why it couldn't, or null.</summary>
    public string Take(Vector2 tile)
    {
        var location = Game1.currentLocation;
        if (!AllowedHere(location)) return "Not in here.";

        if (location.objects.TryGetValue(tile, out var o) && Pickable(o))
        {
            if (Busy(o) is { } why) return why;
            var back = ItemRegistry.Create(o.QualifiedItemId, allowNull: true);
            if (back == null) return "Use your pickaxe or axe on that one.";
            return GiveBack(back, () =>
            {
                o.performRemoveAction();
                location.objects.Remove(tile);
                location.modData.Remove(Key(tile));
            }) ? null : Full;
        }

        if (FurnitureAt(location, tile, false) is { } furniture) return TakeFurniture(location, furniture);

        var decoration = Decorations(location).LastOrDefault(d => d.Tile == tile);
        if (decoration.Item != null)
        {
            var item = decoration.Item;
            var at = item.modData[AtKey];
            item.modData.Remove(AtKey);
            var storage = Me.team.GetOrCreateGlobalInventory(DecorId);
            if (GiveBack(item, () => { storage.Remove(item); storage.RemoveEmptySlots(); })) return null;
            item.modData[AtKey] = at;
            return Full;
        }

        if (FurnitureAt(location, tile, true) is { } rug) return TakeFurniture(location, rug);

        if (location.terrainFeatures.TryGetValue(tile, out var feature) && feature is Flooring floor && floor.GetData()?.ItemId is { } id)
            return GiveBack(ItemRegistry.Create(id), () => location.terrainFeatures.Remove(tile)) ? null : Full;

        return "Nothing of yours there to pick up.";
    }

    static string TakeFurniture(GameLocation location, Furniture furniture)
    {
        if (!furniture.canBeRemoved(Me)) return "Take what's on it first (or stop sitting).";
        if (!Me.couldInventoryAcceptThisItem(furniture)) return Full;
        furniture.performRemoveAction();
        location.furniture.Remove(furniture);
        Me.addItemToInventory(furniture);
        Game1.playSound("coin");
        return null;
    }

    // ---------------------------------------------------------------- clicks

    /// <summary>Handle a click while it's on. Returns true when the game shouldn't see it.</summary>
    public bool Click(SButton button, ModConfig config, Vector2 tile, Vector2 uiPoint)
    {
        if (!Active) return false;
        bool take = config.TakeBackKey.JustPressed();
        if (!take && button != SButton.MouseLeft) return false;
        // toolbar, clock and the like keep working
        if (Game1.onScreenMenus.Any(menu => menu.isWithinBounds((int)uiPoint.X, (int)uiPoint.Y))) return false;

        var location = Game1.currentLocation;
        if (!take)
        {
            if (!Handles(Me.CurrentItem) || ForATable(location, tile, Me.CurrentItem)) return false;
            // leave clicks on people and animals alone
            var point = Middle(tile).ToPoint();
            if (location.characters.Any(c => c.GetBoundingBox().Contains(point))
                || location.animals.Values.Any(a => a.GetBoundingBox().Contains(point))) return false;
        }

        var problem = take ? Take(tile) : Put(tile);
        if (problem != null) Game1.showRedMessage(problem);
        return true;
    }

    // ---------------------------------------------------------------- drawing

    static string _where;
    static List<(Item Item, Vector2 Tile)> _here = new();
    static int _count = -1, _checked;

    static List<(Item Item, Vector2 Tile)> Decorations(GameLocation location)
    {
        if (!Me.team.globalInventories.TryGetValue(DecorId, out var storage)) return new();
        // re-read only when something changed, or now and then for co-op
        if (_where == location.NameOrUniqueName && _count == storage.Count && Game1.ticks - _checked < 60) return _here;
        _where = location.NameOrUniqueName;
        _count = storage.Count;
        _checked = Game1.ticks;
        _here = new();
        foreach (var item in storage)
        {
            if (item == null || !item.modData.TryGetValue(AtKey, out var at)) continue;
            var parts = at.Split('|');
            if (parts.Length == 3 && parts[0] == _where && int.TryParse(parts[1], out int x) && int.TryParse(parts[2], out int y))
                _here.Add((item, new Vector2(x, y)));
        }
        return _here;
    }

    /// <summary>Called when a save loads, so nothing from the last one is drawn.</summary>
    public void Reset()
    {
        Active = false;
        _where = null;
    }

    /// <summary>The decorations, drawn with the world so the farmer passes over them.</summary>
    public void DrawDecorations(SpriteBatch b)
    {
        foreach (var (item, tile) in Decorations(Game1.currentLocation))
        {
            var screen = Game1.GlobalToLocal(Game1.viewport, tile * 64f);
            if (screen.X < -128 || screen.Y < -128 || screen.X > Game1.viewport.Width + 64 || screen.Y > Game1.viewport.Height + 64) continue;
            item.drawInMenu(b, screen, 1f, 1f, (tile.Y * 64f + 16f) / 10000f, StackDrawType.Hide);
        }
    }

    /// <summary>The square under the mouse, and a faint copy of what's about to go there.</summary>
    public void DrawCursor(SpriteBatch b, Vector2 tile, Color accent)
    {
        var location = Game1.currentLocation;
        var item = Me.CurrentItem;
        bool placing = Handles(item) && !ForATable(location, tile, item);
        int wide = 1, high = 1;
        if (placing && item is Furniture f)
        {
            wide = f.getTilesWide();
            high = f.getTilesHigh();
            if (f.TileLocation != tile) f.TileLocation = tile;
        }
        bool free = !placing || IsFree(location, tile, item);
        var colour = !placing ? accent : free ? Color.LimeGreen : Color.Red;

        var corner = Game1.GlobalToLocal(Game1.viewport, tile * 64f);
        var box = new Rectangle((int)corner.X, (int)corner.Y, wide * 64, high * 64);
        if (placing) ValleyFinder.Draw.Rect(b, box, colour * 0.25f);
        ValleyFinder.Draw.Border(b, box, colour, 3);
        if (placing && item is SObject o && IsReal(o)) o.draw(b, (int)tile.X, (int)tile.Y, 0.55f);
        else if (placing) item.drawInMenu(b, corner, 1f, 0.6f, 1f, StackDrawType.Hide);
    }
}
