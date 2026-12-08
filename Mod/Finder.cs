using Microsoft.Xna.Framework;
using StardewValley;
using StardewValley.Buildings;
using StardewValley.Characters;
using StardewValley.Objects;
using StardewValley.TerrainFeatures;
using SObject = StardewValley.Object;

namespace ValleyFinder;

/// <summary>One thing the finder can show in a list and (usually) lead you to.</summary>
public class Hit
{
    public string Title = "";
    public string Sub = "";
    public GameLocation Location;
    public Point? Tile;
    /// <summary>Set for people and pets, so the arrow follows them as they walk.</summary>
    public NPC Npc;
    public string ItemId;
    public Func<List<string>> Details;

    public bool CanTrack => Location != null || Npc != null;
}

/// <summary>Reads the live game to answer "where is it?". Never changes anything in the world.</summary>
public static class Finder
{
    public static bool Match(string text, string query)
        => string.IsNullOrWhiteSpace(query) || Squash(text).Contains(Squash(query), StringComparison.OrdinalIgnoreCase);

    static readonly Dictionary<string, string> Squashed = new();

    static string Squash(string s)
    {
        s ??= "";
        if (Squashed.TryGetValue(s, out var done)) return done;
        if (Squashed.Count > 20000) Squashed.Clear();
        return Squashed[s] = new string(s.Where(char.IsLetterOrDigit).ToArray());
    }

    /// <summary>Exact name first, then names starting with the query, then the rest.</summary>
    public static int Rank(string name, string query)
    {
        var n = Squash(name); var q = Squash(query);
        if (q.Length == 0) return 1; // nothing typed: keep plain alphabetical order
        if (n.Equals(q, StringComparison.OrdinalIgnoreCase)) return 0;
        return n.StartsWith(q, StringComparison.OrdinalIgnoreCase) ? 1 : 2;
    }

    public static IEnumerable<GameLocation> Locations()
    {
        var list = new List<GameLocation>();
        Utility.ForEachLocation(l => { list.Add(l); return true; });
        return list;
    }

    public static string PlaceName(GameLocation l)
    {
        if (l == null) return "somewhere";
        // the game names these after the farm, which reads the same as the farm itself
        if (l is StardewValley.Locations.Cabin) return "Cabin";
        if (l.Name == "FarmHouse") return "Farmhouse";
        string name = null;
        try { name = l.DisplayName; } catch { }
        // some places (the island ones) only have their internal name
        if (string.IsNullOrWhiteSpace(name) || name == l.Name) name = Prettify(l.Name);
        return name;
    }

    /// <summary>"AnimalShop" -> "Animal Shop".</summary>
    public static string Prettify(string id)
    {
        if (string.IsNullOrEmpty(id)) return "";
        var sb = new System.Text.StringBuilder();
        for (int i = 0; i < id.Length; i++)
        {
            char c = id[i];
            if (c == '_') { sb.Append(' '); continue; }
            if (i > 0 && char.IsUpper(c) && char.IsLower(id[i - 1])) sb.Append(' ');
            sb.Append(c);
        }
        return sb.ToString();
    }

    static string At(GameLocation l, Point? tile)
        => tile == null ? PlaceName(l) : $"{PlaceName(l)} ({tile.Value.X}, {tile.Value.Y})";

    // ---------------------------------------------------------------- people

    public static List<Hit> People(string query)
    {
        var hits = new List<Hit>();
        var seen = new HashSet<string>();
        Utility.ForEachCharacter(npc =>
        {
            bool companion = npc is Pet || npc is Horse;
            if (!companion && !(npc.IsVillager && (npc.CanSocialize || Game1.player.friendshipData.ContainsKey(npc.Name))))
                return true;
            string name = string.IsNullOrWhiteSpace(npc.displayName) ? (npc is Horse ? "Your horse" : npc.Name) : npc.displayName;
            if (!Match(name, query) && !(npc is Horse && Match("horse", query)) && !(npc is Pet && Match("pet", query)))
                return true;
            if (!seen.Add(npc.Name + "|" + name)) return true;
            var loc = npc.currentLocation;
            hits.Add(new Hit
            {
                Title = name,
                Sub = loc == null ? "Not around right now" : PlaceName(loc),
                Location = loc,
                Tile = loc == null ? null : npc.TilePoint,
                Npc = npc,
                Details = () => PersonDetails(npc)
            });
            return true;
        });
        return hits.OrderBy(h => Rank(h.Title, query)).ThenBy(h => h.Title).ToList();
    }

    static List<string> PersonDetails(NPC npc)
    {
        var lines = new List<string>
        {
            "Right now: " + At(npc.currentLocation, npc.currentLocation == null ? null : npc.TilePoint)
        };
        if (npc is Pet || npc is Horse) return lines;
        lines.Add($"Hearts: {Game1.player.getFriendshipHeartLevelForNPC(npc.Name)}");
        if (!string.IsNullOrEmpty(npc.Birthday_Season))
            lines.Add($"Birthday: {Cap(npc.Birthday_Season)} {npc.Birthday_Day}");
        if (Game1.player.friendshipData.TryGetValue(npc.Name, out var f))
        {
            lines.Add(f.TalkedToToday ? "Talked to today: yes" : "Talked to today: not yet");
            lines.Add($"Gifts this week: {f.GiftsThisWeek}/2");
        }
        var loved = LovedGifts(npc);
        if (loved.Count > 0) lines.Add("Loves: " + string.Join(", ", loved));
        return lines;
    }

    public static List<string> LovedGifts(NPC npc)
    {
        var names = new List<string>();
        if (npc == null || !Game1.NPCGiftTastes.TryGetValue(npc.Name, out var raw)) return names;
        var fields = raw.Split('/');
        if (fields.Length < 2) return names;
        foreach (var id in fields[1].Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            if (id.StartsWith('-')) continue; // a whole category
            var data = ItemRegistry.GetData(id);
            if (data != null) names.Add(data.DisplayName);
        }
        return names;
    }

    // ---------------------------------------------------------------- items you own or can see

    class Stash
    {
        public Item Sample;
        public int Count;
        public string Where;
        public GameLocation Location;
        public Point? Tile;
    }

    public static List<Hit> Items(string query, int limit = 200)
    {
        var found = new Dictionary<string, Stash>();

        void Add(Item item, string where, GameLocation loc, Point? tile)
        {
            if (item == null || !Match(item.DisplayName, query)) return;
            string key = item.QualifiedItemId + "|" + where + "|" + loc?.NameOrUniqueName + "|" + tile;
            if (!found.TryGetValue(key, out var s))
                found[key] = s = new Stash { Sample = item, Where = where, Location = loc, Tile = tile };
            s.Count += Math.Max(1, item.Stack);
        }

        foreach (var item in Game1.player.Items) Add(item, "Your backpack", null, null);

        for (int bag = 1; bag <= Boosts.Bags; bag++)
            foreach (var item in Boosts.BagItems(bag)) Add(item, "Extra bag " + bag, null, null);

        var seenInventories = new HashSet<object>(ReferenceEqualityComparer.Instance);
        void AddChest(Chest chest, string where, GameLocation loc, Point? tile)
        {
            if (chest == null) return;
            var inventory = chest.GetItemsForPlayer();
            if (!seenInventories.Add(inventory)) return; // junimo chests share one inventory
            foreach (var item in inventory) Add(item, where, loc, tile);
        }

        foreach (var loc in Locations())
        {
            foreach (var pair in loc.Objects.Pairs)
            {
                var tile = pair.Key.ToPoint();
                var obj = pair.Value;
                if (obj is Chest chest)
                {
                    if (chest.playerChest.Value) AddChest(chest, chest.DisplayName, loc, tile);
                }
                else
                {
                    if (obj.heldObject.Value is Chest grabber) AddChest(grabber, obj.DisplayName, loc, tile);
                    else if (obj.readyForHarvest.Value && obj.heldObject.Value != null) Add(obj.heldObject.Value, "Ready in " + obj.DisplayName, loc, tile);
                    if (obj.IsSpawnedObject) Add(obj, "Lying on the ground", loc, tile);
                    else if (obj.Category != SObject.litterCategory && obj.QualifiedItemId is not ("(O)590" or "(O)SeedSpot") && !obj.IsBreakableStone() && !obj.IsWeeds() && !obj.IsTwig())
                        Add(obj, "Placed down", loc, tile);
                }
            }
            foreach (var furniture in loc.furniture)
                if (furniture is StorageFurniture dresser)
                    foreach (var item in dresser.heldItems) Add(item, dresser.DisplayName, loc, dresser.TileLocation.ToPoint());
            var fridge = loc.GetFridge(false);
            if (fridge != null) AddChest(fridge, "Fridge", loc, loc.GetFridgePosition());
            foreach (var building in loc.buildings)
            {
                var door = new Point(building.tileX.Value + building.tilesWide.Value / 2, building.tileY.Value + building.tilesHigh.Value - 1);
                if (building is JunimoHut hut) AddChest(hut.GetOutputChest(), "Junimo Hut", loc, door);
                foreach (var chest in building.buildingChests) AddChest(chest, Prettify(building.buildingType.Value), loc, door);
            }
        }

        return found.Values
            .OrderBy(s => Rank(s.Sample.DisplayName, query))
            .ThenBy(s => s.Sample.DisplayName)
            .ThenByDescending(s => s.Count)
            .Take(limit)
            .Select(s => new Hit
            {
                Title = $"{s.Sample.DisplayName} x{s.Count}",
                Sub = s.Location == null ? s.Where : $"{s.Where} - {PlaceName(s.Location)}",
                Location = s.Location,
                Tile = s.Tile,
                ItemId = s.Sample.QualifiedItemId,
                Details = () => new List<string>
                {
                    $"How many: {s.Count}",
                    "In: " + s.Where,
                    s.Location != null ? "At: " + At(s.Location, s.Tile)
                        : s.Where == "Your backpack" ? "You are carrying it." : "Open it from the Boosts tab, under Backpack."
                }
            })
            .ToList();
    }

    // ---------------------------------------------------------------- ready right now

    class Group
    {
        public string Kind, Name, ItemId;
        public GameLocation Location;
        public List<Point> Tiles = new();
    }

    public static List<Hit> Ready(string query)
    {
        var groups = new Dictionary<string, Group>();
        void Add(string kind, string name, string itemId, GameLocation loc, Point tile)
        {
            string key = kind + "|" + name + "|" + loc.NameOrUniqueName;
            if (!groups.TryGetValue(key, out var g))
                groups[key] = g = new Group { Kind = kind, Name = name, ItemId = itemId, Location = loc };
            g.Tiles.Add(tile);
        }
        string NameOf(string id) => ItemRegistry.GetDataOrErrorItem(id).DisplayName;

        foreach (var loc in Locations())
        {
            foreach (var pair in loc.Objects.Pairs)
            {
                var tile = pair.Key.ToPoint();
                var obj = pair.Value;
                if (obj is IndoorPot pot)
                {
                    var potDirt = pot.hoeDirt.Value;
                    if (potDirt?.crop != null && potDirt.readyForHarvest())
                        Add("Crop", NameOf(potDirt.crop.indexOfHarvest.Value), potDirt.crop.indexOfHarvest.Value, loc, tile);
                }
                else if (obj.QualifiedItemId is "(O)590" or "(O)SeedSpot")
                    Add("Dig spot", obj.DisplayName, obj.QualifiedItemId, loc, tile);
                else if (obj.IsSpawnedObject)
                    Add("Forage", obj.DisplayName, obj.QualifiedItemId, loc, tile);
                else if (obj.readyForHarvest.Value && obj.heldObject.Value != null)
                    Add("Machine", $"{obj.heldObject.Value.DisplayName} in {obj.DisplayName}", obj.heldObject.Value.QualifiedItemId, loc, tile);
            }
            foreach (var pair in loc.terrainFeatures.Pairs)
            {
                var tile = pair.Key.ToPoint();
                if (pair.Value is HoeDirt dirt && dirt.crop != null && dirt.readyForHarvest())
                {
                    var id = dirt.crop.indexOfHarvest.Value;
                    if (dirt.crop.forageCrop.Value) Add("Forage", "Wild crop", null, loc, tile);
                    else Add("Crop", NameOf(id), id, loc, tile);
                }
                else if (pair.Value is FruitTree tree && tree.fruit.Count > 0)
                    Add("Fruit tree", tree.fruit[0].DisplayName, tree.fruit[0].QualifiedItemId, loc, tile);
            }
        }

        var here = Game1.player.currentLocation;
        var me = Game1.player.TilePoint;
        return groups.Values
            .Where(g => Match(g.Name, query) || Match(g.Kind, query) || Match(PlaceName(g.Location), query))
            .OrderBy(g => g.Location == here ? 0 : 1)
            .ThenBy(g => g.Kind).ThenBy(g => g.Name)
            .Select(g =>
            {
                var nearest = g.Location == here
                    ? g.Tiles.OrderBy(t => Math.Abs(t.X - me.X) + Math.Abs(t.Y - me.Y)).First()
                    : g.Tiles[0];
                return new Hit
                {
                    Title = $"{g.Name} x{g.Tiles.Count}",
                    Sub = $"{g.Kind} - {PlaceName(g.Location)}",
                    Location = g.Location,
                    Tile = nearest,
                    ItemId = g.ItemId,
                    Details = () => new List<string>
                    {
                        "Type: " + g.Kind,
                        $"How many: {g.Tiles.Count}",
                        "Where: " + PlaceName(g.Location),
                        "Spots: " + string.Join("  ", g.Tiles.Take(12).Select(t => $"({t.X},{t.Y})")) + (g.Tiles.Count > 12 ? " ..." : "")
                    }
                };
            })
            .ToList();
    }

    // ---------------------------------------------------------------- places

    public static List<Hit> Places(string query)
    {
        return Locations()
            .Where(l => Match(PlaceName(l), query) || Match(l.Name, query))
            .Select(l => new Hit
            {
                Title = PlaceName(l),
                Sub = l.ParentBuilding != null ? "Farm building" : l.IsOutdoors ? "Outdoors" : "Indoors",
                Location = l,
                Details = () =>
                {
                    var people = l.characters.Where(c => c.IsVillager).Select(c => c.displayName).ToList();
                    return new List<string>
                    {
                        "Who's there: " + (people.Count == 0 ? "nobody" : string.Join(", ", people))
                    };
                }
            })
            .OrderBy(h => Rank(h.Title, query)).ThenBy(h => h.Title)
            .ToList();
    }

    // ---------------------------------------------------------------- today

    public static string Cap(string s) => string.IsNullOrEmpty(s) ? "" : char.ToUpper(s[0]) + s[1..];

    public static string LuckText()
    {
        double luck = Game1.player.DailyLuck;
        return luck > 0.07 ? "Very lucky" : luck > 0.02 ? "Lucky" : luck >= -0.02 ? "Normal" : luck >= -0.07 ? "Unlucky" : "Very unlucky";
    }

    static string WeatherName(string w) => w switch
    {
        "Sun" => "Sunny", "Rain" => "Rain", "GreenRain" => "Green rain", "Storm" => "Storm", "Snow" => "Snow",
        "Wind" => "Windy", "Festival" => "Festival day", "Wedding" => "Wedding day", _ => w
    };

    public static string WeatherToday()
    {
        var w = Game1.netWorldState.Value.GetWeatherForLocation("Default");
        return WeatherName(w.IsLightning ? "Storm" : w.IsGreenRain ? "GreenRain" : w.IsRaining ? "Rain"
            : w.IsSnowing ? "Snow" : w.IsDebrisWeather ? "Wind" : "Sun");
    }

    public static string WeatherTomorrow() => WeatherName(Game1.weatherForTomorrow);

    /// <summary>Birthdays from today up to <paramref name="days"/> days ahead.</summary>
    public static List<(NPC Npc, int InDays)> Birthdays(int days)
    {
        string[] seasons = { "spring", "summer", "fall", "winter" };
        int today = Array.IndexOf(seasons, Game1.currentSeason) * 28 + Game1.dayOfMonth - 1;
        var list = new List<(NPC, int)>();
        var seen = new HashSet<string>();
        Utility.ForEachVillager(npc =>
        {
            int season = Array.IndexOf(seasons, npc.Birthday_Season);
            if (season >= 0 && npc.CanSocialize && seen.Add(npc.Name))
            {
                int diff = (season * 28 + npc.Birthday_Day - 1 - today + 112) % 112;
                if (diff <= days) list.Add((npc, diff));
            }
            return true;
        });
        return list.OrderBy(p => p.Item2).ToList();
    }

    public static List<string> TodayLines()
    {
        var lines = new List<string>
        {
            $"{Cap(Game1.currentSeason)} {Game1.dayOfMonth}, year {Game1.year}",
            $"Weather: {WeatherToday()}   Tomorrow: {WeatherTomorrow()}",
            $"Daily luck: {LuckText()}"
        };
        if (Utility.isFestivalDay()) lines.Add("There is a festival today!");
        if (Game1.dayOfMonth % 7 is 5 or 0) lines.Add("The Travelling Cart is in Cindersap Forest today.");
        var ready = Ready("");
        int Count(string kind) => ready.Where(h => h.Sub.StartsWith(kind)).Sum(h => int.Parse(h.Title[(h.Title.LastIndexOf('x') + 1)..]));
        lines.Add($"Ready now: {Count("Crop")} crops, {Count("Machine")} machines, {Count("Fruit tree")} fruit trees");
        lines.Add($"Out in the world: {Count("Forage")} forage, {Count("Dig spot")} dig spots");
        return lines;
    }
}
