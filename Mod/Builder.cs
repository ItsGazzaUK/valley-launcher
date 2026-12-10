using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using StardewValley;
using StardewValley.Buildings;
using StardewValley.GameData.Buildings;
using StardewValley.TerrainFeatures;
using StardewValley.TokenizableStrings;

namespace ValleyFinder;

/// <summary>
/// Build anything: put any building up at once and for free, on any outdoor map with room for it.
/// What was built here can be taken down again while it's still as empty as the day it went up.
/// </summary>
public class Builder
{
    const string BuiltKey = "GazzaUK.ValleyFinder/Built";
    // the farm already has these, and a second one confuses the game
    static readonly string[] NotOffered = { "Farmhouse", "Greenhouse" };

    public bool Active => Choice != null || Removing;
    public string Choice { get; private set; }
    public bool Removing { get; private set; }

    public static List<(string Id, string Name)> Kinds()
        => Game1.buildingData.Where(p => !NotOffered.Contains(p.Key))
            .Select(p => (p.Key, TokenParser.ParseText(p.Value.Name) is { Length: > 0 } name ? name : p.Key))
            .OrderBy(p => p.Item2).ToList();

    public void Start(string typeId)
    {
        Choice = typeId;
        Removing = false;
    }

    public void StartRemoving()
    {
        Choice = null;
        Removing = true;
    }

    public void Off()
    {
        Choice = null;
        Removing = false;
    }

    static Point SizeOf(string typeId) => Game1.buildingData.TryGetValue(typeId, out BuildingData data) ? data.Size : new Point(1, 1);

    /// <summary>Why a building can't go with its top left corner here, or null when it can.</summary>
    public static string Problem(string typeId, Vector2 tile)
    {
        var location = Game1.currentLocation;
        if (!Game1.IsMasterGame) return "Only the farm's owner can build.";
        if (!location.IsOutdoors || !PlaceAnywhere.AllowedHere(location)) return "Go outside, somewhere that stays put.";
        if (typeId == "Cabin" && !location.IsFarm) return "Cabins go on the farm.";
        var size = SizeOf(typeId);
        var area = new Rectangle((int)tile.X, (int)tile.Y, size.X, size.Y);
        for (int x = area.Left; x < area.Right; x++)
            for (int y = area.Top; y < area.Bottom; y++)
            {
                var at = new Vector2(x, y);
                if (!location.isTileOnMap(at)) return "That would hang off the map.";
                // nothing may end up hidden under it
                if (location.getBuildingAt(at) != null) return "There's a building there.";
                if (location.objects.ContainsKey(at) || location.GetFurnitureAt(at) != null) return "Clear the things on that spot first.";
                if (location.terrainFeatures.TryGetValue(at, out var feature) && feature is not Flooring && feature is not HoeDirt { crop: null })
                    return "Clear the trees and crops first.";
                if (location.resourceClumps.Any(c => c.occupiesTile(x, y))) return "Clear the big rocks and stumps first.";
                if (location.warps.Any(w => w.X == x && w.Y == y)) return "That would block a way out.";
                if (Plants.At(at) != null) return "One of your bushes is there.";
            }
        var pixels = new Rectangle(area.X * 64, area.Y * 64, area.Width * 64, area.Height * 64);
        if (location.farmers.Any(f => f.GetBoundingBox().Intersects(pixels))) return "You're standing there.";
        if (location.characters.Any(c => c.GetBoundingBox().Intersects(pixels))) return "Someone is standing there.";
        return null;
    }

    /// <summary>Returns why not, or null once it's up.</summary>
    public string Build(string typeId, Vector2 tile)
    {
        if (Problem(typeId, tile) is { } why) return why;
        if (!Game1.currentLocation.buildStructure(typeId, tile, Game1.player, out var building, magicalConstruction: true, skipSafetyChecks: true))
            return "The game couldn't build that one.";
        var inside = building.GetIndoors();
        building.modData[BuiltKey] = $"{inside?.objects.Length ?? 0},{inside?.furniture.Count ?? 0}";
        Game1.playSound("axe");
        Game1.playSound("wand");
        return null;
    }

    /// <summary>Take down a building made here. Returns why not, or null.</summary>
    public string TakeDown(Vector2 tile)
    {
        var location = Game1.currentLocation;
        if (!Game1.IsMasterGame) return "Only the farm's owner can do that.";
        var building = location.getBuildingAt(tile);
        if (building == null) return "There's no building there.";
        if (!building.modData.TryGetValue(BuiltKey, out var counts)) return "I only take down buildings made here. Use Robin for the others.";
        if (building.isCabin) return "Cabins belong to a player; take them down at Robin's.";
        var inside = building.GetIndoors();
        if (inside != null)
        {
            var parts = counts.Split(',');
            if (inside.objects.Length > int.Parse(parts[0]) || inside.furniture.Count > int.Parse(parts[1])
                || inside.animals.Length > 0 || inside.characters.Count > 0 || inside.farmers.Any())
                return "Empty it first - there's something or someone inside.";
        }
        if (!location.destroyStructure(building)) return "The game wouldn't take it down.";
        Game1.playSound("explosion");
        return null;
    }

    public void DrawCursor(SpriteBatch b, Vector2 tile)
    {
        var size = Choice == null ? new Point(1, 1) : SizeOf(Choice);
        bool ok = Choice == null ? Game1.currentLocation.getBuildingAt(tile) is { } at && at.modData.ContainsKey(BuiltKey) : Problem(Choice, tile) == null;
        var corner = Game1.GlobalToLocal(Game1.viewport, tile * 64f);
        var box = new Rectangle((int)corner.X, (int)corner.Y, size.X * 64, size.Y * 64);
        var colour = ok ? Color.LimeGreen : Color.Red;
        ValleyFinder.Draw.Rect(b, box, colour * 0.25f);
        ValleyFinder.Draw.Border(b, box, colour, 3);
    }
}
