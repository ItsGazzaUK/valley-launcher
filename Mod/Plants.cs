using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using StardewValley;
using StardewValley.Tools;

namespace ValleyFinder;

/// <summary>
/// Plant anything: the item goes in the ground and grows a bush that gives more of it every few days.
/// The planted item is kept in a storage of the farm's own, and comes back when the bush is dug up.
/// </summary>
public class Plants
{
    const string StoreId = "GazzaUK.ValleyFinder_Plants", AtKey = "GazzaUK.ValleyFinder/Plant";
    public const int Days = 3;

    static Farmer Me => Game1.player;

    /// <param name="Since">The day count when planted or last picked.</param>
    public record Plant(Item Seed, string Where, Vector2 Tile, int Since)
    {
        public bool Ready => (int)Game1.stats.DaysPlayed - Since >= Days;
        public int DaysLeft => Math.Max(0, Days - ((int)Game1.stats.DaysPlayed - Since));
    }

    static IEnumerable<Plant> All()
    {
        if (!Me.team.globalInventories.TryGetValue(StoreId, out var storage)) yield break;
        foreach (var item in storage)
        {
            if (item == null || !item.modData.TryGetValue(AtKey, out var at)) continue;
            var p = at.Split('|');
            if (p.Length == 4 && int.TryParse(p[1], out int x) && int.TryParse(p[2], out int y) && int.TryParse(p[3], out int since))
                yield return new Plant(item, p[0], new Vector2(x, y), since);
        }
    }

    public static Plant At(Vector2 tile)
        => All().FirstOrDefault(p => p.Where == Game1.currentLocation.NameOrUniqueName && p.Tile == tile);

    static void Stamp(Item seed, string where, Vector2 tile, int since) => seed.modData[AtKey] = $"{where}|{(int)tile.X}|{(int)tile.Y}|{since}";

    /// <summary>Plant one of what's in hand. Returns why not, or null.</summary>
    public string Sow(Vector2 tile)
    {
        var location = Game1.currentLocation;
        var item = Me.CurrentItem;
        if (item == null || item is Tool and not MeleeWeapon) return "Hold the thing you want to grow (not a tool).";
        if (!PlaceAnywhere.AllowedHere(location)) return "Not in here - this place gets rebuilt, so it would be lost.";
        if (At(tile) != null || location.objects.ContainsKey(tile)) return "There's already something on that spot.";
        var seed = item.Stack > 1 ? item.getOne() : item;
        if (item.Stack > 1) item.Stack--;
        else Me.removeItemFromInventory(item);
        seed.Stack = 1;
        Stamp(seed, location.NameOrUniqueName, tile, (int)Game1.stats.DaysPlayed);
        Me.team.GetOrCreateGlobalInventory(StoreId).Add(seed);
        location.playSound("dirtyHit");
        return null;
    }

    /// <summary>Pick a ready bush. Returns a message to show.</summary>
    public string Pick(Plant plant)
    {
        if (!plant.Ready) return $"Your {plant.Seed.DisplayName} bush needs {plant.DaysLeft} more day{(plant.DaysLeft == 1 ? "" : "s")}.";
        var crop = plant.Seed.getOne();
        crop.modData.Remove(AtKey);
        crop.Stack = plant.Seed.maximumStackSize() > 1 ? 3 : 1;
        if (!Me.couldInventoryAcceptThisItem(crop)) return "Your backpack is full.";
        var message = $"Picked {crop.Stack} {crop.DisplayName}.";
        Me.addItemToInventory(crop);
        Stamp(plant.Seed, plant.Where, plant.Tile, (int)Game1.stats.DaysPlayed);
        Game1.playSound("harvest");
        return message;
    }

    /// <summary>Dig a bush up and get the planted item back.</summary>
    public string Dig(Plant plant)
    {
        var seed = plant.Seed;
        var at = seed.modData[AtKey];
        seed.modData.Remove(AtKey);
        if (!Me.couldInventoryAcceptThisItem(seed))
        {
            seed.modData[AtKey] = at;
            return "Your backpack is full.";
        }
        var storage = Me.team.GetOrCreateGlobalInventory(StoreId);
        storage.Remove(seed);
        storage.RemoveEmptySlots();
        Me.addItemToInventory(seed);
        Game1.playSound("dirtyHit");
        return null;
    }

    public void Draw(SpriteBatch b)
    {
        var where = Game1.currentLocation.NameOrUniqueName;
        foreach (var plant in All())
        {
            if (plant.Where != where) continue;
            var screen = Game1.GlobalToLocal(Game1.viewport, plant.Tile * 64f);
            if (screen.X < -128 || screen.Y < -128 || screen.X > Game1.viewport.Width + 64 || screen.Y > Game1.viewport.Height + 64) continue;
            float layer = (plant.Tile.Y * 64f + 40f) / 10000f;
            var data = ItemRegistry.GetDataOrErrorItem(plant.Seed.QualifiedItemId);
            var source = data.GetSourceRect();
            float fit = 16f / Math.Max(source.Width, source.Height);
            // a young shoot at first, then a leafy bush
            bool young = (int)Game1.stats.DaysPlayed - plant.Since < 1;
            var bush = new Rectangle((int)Game1.season * 16, 224, 16, 32);
            float scale = young ? 2.5f : 4f;
            var foot = screen + new Vector2(32f, 64f);
            b.Draw(Game1.content.Load<Texture2D>("TileSheets\\bushes"), foot, bush, Color.White, 0f, new Vector2(8f, 32f), scale, SpriteEffects.None, layer);
            if (!plant.Ready) continue;
            // the fruit: little copies of the thing itself
            foreach (var spot in new[] { new Vector2(-16f, -50f), new Vector2(16f, -38f), new Vector2(-6f, -22f) })
                b.Draw(data.GetTexture(), foot + spot, source, Color.White, 0f, new Vector2(source.Width / 2f, source.Height / 2f), 2f * fit,
                    SpriteEffects.None, layer + 0.0001f);
        }
    }
}
