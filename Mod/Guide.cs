using StardewValley;
using StardewValley.GameData;

namespace ValleyFinder;

/// <summary>"How do I get one?" answered from the game's own data files, so modded items are covered too.</summary>
public static class Guide
{
    record Entry(string Id, string Name);

    static List<Entry> _catalogue;

    static List<Entry> Catalogue()
    {
        if (_catalogue != null) return _catalogue;
        var list = new List<Entry>();
        foreach (var type in ItemRegistry.ItemTypes)
        {
            // clothes, furniture and floors would bury the useful results
            if (type.Identifier is not ("(O)" or "(BC)" or "(W)" or "(B)" or "(H)" or "(T)")) continue;
            foreach (var id in type.GetAllIds())
            {
                var data = ItemRegistry.GetData(type.Identifier + id);
                if (data != null && !string.IsNullOrWhiteSpace(data.DisplayName) && data.Category != -20)
                    list.Add(new Entry(data.QualifiedItemId, data.DisplayName));
            }
        }
        return _catalogue = list.GroupBy(e => e.Name).Select(g => g.First()).OrderBy(e => e.Name).ToList();
    }

    /// <summary>Called when a save loads, because mods can add items.</summary>
    public static void Reset() => _catalogue = null;

    public static List<Hit> Search(string query, int limit = 200)
    {
        return Catalogue()
            .Where(e => Finder.Match(e.Name, query))
            .OrderBy(e => Finder.Rank(e.Name, query)).ThenBy(e => e.Name[0] < 128 && char.IsLetterOrDigit(e.Name[0]) ? 0 : 1).ThenBy(e => e.Name)
            .Take(limit)
            .Select(e =>
            {
                var hit = new Hit { Title = e.Name, Sub = "How to get it", ItemId = e.Id };
                hit.Details = () => Sources(e.Id);
                return hit;
            })
            .ToList();
    }

    static bool Same(string raw, string qualifiedId)
    {
        if (string.IsNullOrEmpty(raw) || raw.Contains(' ')) return false; // item queries such as "ALL_ITEMS (O)"
        if (raw.StartsWith('(')) return raw == qualifiedId;
        return "(O)" + raw == qualifiedId;
    }

    static string Seasons(IEnumerable<Season> seasons)
    {
        var list = seasons?.Select(s => s.ToString().ToLowerInvariant()).ToList();
        return list == null || list.Count == 0 || list.Count == 4 ? "any season" : string.Join("/", list);
    }

    static string SeasonNote(Season? season, string condition)
    {
        if (season != null) return " (" + season.Value.ToString().ToLowerInvariant() + ")";
        if (string.IsNullOrEmpty(condition)) return "";
        var m = System.Text.RegularExpressions.Regex.Match(condition, @"(?<!!)(?:LOCATION_)?SEASON (?:Here |Target )?((?:(?:spring|summer|fall|winter)\s?)+)",
            System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        return m.Success ? " (" + m.Groups[1].Value.Trim().ToLowerInvariant().Replace(' ', '/') + ")" : "";
    }

    static readonly Dictionary<string, string> ShopNames = new()
    {
        ["SeedShop"] = "Pierre's General Store", ["Blacksmith"] = "Clint's Blacksmith", ["AnimalShop"] = "Marnie's Ranch",
        ["FishShop"] = "Willy's Fish Shop", ["Carpenter"] = "Robin's Carpenter Shop", ["Saloon"] = "the Stardrop Saloon",
        ["Hospital"] = "Harvey's Clinic", ["Joja"] = "JojaMart", ["Sandy"] = "the Oasis (desert)", ["Traveler"] = "the Travelling Cart",
        ["DesertTrade"] = "the Desert Trader", ["Dwarf"] = "the Dwarf (mines)", ["ShadowShop"] = "Krobus (sewers)",
        ["HatMouse"] = "the Hat Mouse", ["AdventureShop"] = "the Adventurer's Guild", ["IslandTrade"] = "the Island Trader",
        ["QiGemShop"] = "Mr. Qi's Walnut Room", ["Casino"] = "the Casino", ["VolcanoShop"] = "the Volcano Dwarf"
    };

    // mining, monsters and gathering aren't listed in the game's data files
    static readonly Dictionary<string, string> Tips = new()
    {
        ["(O)378"] = "Break copper rocks: Mines floors 1-39", ["(O)380"] = "Break iron rocks: Mines floors 41-79",
        ["(O)384"] = "Break gold rocks: Mines floors 81-119 and Skull Cavern", ["(O)386"] = "Break iridium rocks: Skull Cavern",
        ["(O)382"] = "Break rocks, especially coal rocks, or burn wood in a Charcoal Kiln", ["(O)390"] = "Break rocks (farm, quarry, mines)",
        ["(O)388"] = "Chop trees", ["(O)709"] = "Break large stumps and logs (needs a better axe), e.g. Secret Woods",
        ["(O)771"] = "Cut weeds", ["(O)92"] = "Chop trees",
        ["(O)80"] = "Pick up in the Mines", ["(O)86"] = "Pick up in the Mines, floors 1-39",
        ["(O)84"] = "Pick up in the Mines, floors 41-79", ["(O)82"] = "Pick up in the Mines, floors 81-119",
        ["(O)78"] = "Pick up or break crates in the Mines", ["(O)66"] = "Amethyst rocks and geodes in the Mines",
        ["(O)68"] = "Topaz rocks and geodes in the Mines", ["(O)62"] = "Aquamarine rocks, Mines floor 40 and deeper",
        ["(O)70"] = "Jade rocks, Mines floor 40 and deeper", ["(O)60"] = "Emerald rocks, Mines floor 80 and deeper",
        ["(O)64"] = "Ruby rocks, Mines floor 80 and deeper", ["(O)72"] = "Diamond rocks, Mines floor 50 and deeper, and Skull Cavern",
        ["(O)74"] = "Very rare: iridium rocks, mystic stones, geodes and Skull Cavern monsters",
        ["(O)766"] = "Defeat slimes", ["(O)767"] = "Defeat bats", ["(O)684"] = "Defeat bugs, grubs and cave flies",
        ["(O)768"] = "Defeat ghosts, bats and metal heads", ["(O)769"] = "Defeat shadow monsters and void spirits"
    };

    public static List<string> Sources(string id)
    {
        var lines = new List<string>();
        var content = Game1.content;

        void Safe(Action action)
        {
            try { action(); } catch { /* a mod's odd data shouldn't break the whole answer */ }
        }

        // what you already have
        Safe(() =>
        {
            var name = ItemRegistry.GetDataOrErrorItem(id).DisplayName;
            var owned = Finder.Items(name).Where(h => h.ItemId == id).ToList();
            if (owned.Count > 0) lines.Add("You have it: " + string.Join("; ", owned.Take(3).Select(h => h.Sub)));
        });

        if (Tips.TryGetValue(id, out var tip)) lines.Add(tip);

        Safe(() =>
        {
            bool festival = false;
            foreach (var pair in DataLoader.Shops(content))
            {
                var entry = pair.Value.Items?.FirstOrDefault(i => Same(i.ItemId, id) || (i.RandomItemId?.Any(r => Same(r, id)) ?? false));
                if (entry == null) continue;
                if (pair.Key.StartsWith("DesertFestival")) { festival = true; continue; }
                var shop = ShopNames.TryGetValue(pair.Key, out var n) ? n : Finder.Prettify(pair.Key);
                lines.Add("Buy at " + shop + SeasonNote(null, entry.Condition));
            }
            if (festival) lines.Add("Sold at a Desert Festival stall (spring)");
        });

        Safe(() =>
        {
            foreach (var pair in DataLoader.Crops(content))
                if (Same(pair.Value.HarvestItemId, id))
                    lines.Add($"Grow it from {ItemRegistry.GetDataOrErrorItem("(O)" + pair.Key).DisplayName} ({Seasons(pair.Value.Seasons)})");
        });

        Safe(() =>
        {
            foreach (var pair in DataLoader.FruitTrees(content))
                if (pair.Value.Fruit?.Any(f => Same(f.ItemId, id)) == true)
                    lines.Add($"Pick from a tree grown from {ItemRegistry.GetDataOrErrorItem("(O)" + pair.Key).DisplayName} ({Seasons(pair.Value.Seasons)})");
        });

        Safe(() =>
        {
            var fish = new List<string>();
            var forage = new List<string>();
            var dig = new List<string>();
            foreach (var pair in DataLoader.Locations(content))
            {
                string place = pair.Key == "Default" ? "most places" : Finder.Prettify(pair.Key);
                var live = pair.Key == "Default" ? null : Game1.getLocationFromName(pair.Key);
                if (live != null) place = Finder.PlaceName(live);
                var f = pair.Value.Fish?.FirstOrDefault(x => Same(x.ItemId, id));
                if (f != null) fish.Add(place + SeasonNote(f.Season, f.Condition));
                var g = pair.Value.Forage?.FirstOrDefault(x => Same(x.ItemId, id));
                if (g != null) forage.Add(place + SeasonNote(g.Season, g.Condition));
                if (pair.Value.ArtifactSpots?.Any(x => Same(x.ItemId, id)) == true) dig.Add(place);
            }
            if (fish.Count > 0) lines.Add("Fish for it in: " + string.Join(", ", fish.Distinct()));
            if (forage.Count > 0) lines.Add("Forage in: " + string.Join(", ", forage.Distinct()));
            if (dig.Count > 0) lines.Add("Dig up at artifact spots in: " + string.Join(", ", dig.Distinct()));
        });

        Safe(() =>
        {
            var fishData = DataLoader.Fish(content);
            if (!id.StartsWith("(O)") || !fishData.TryGetValue(id[3..], out var raw)) return;
            var f = raw.Split('/');
            if (f.Length > 4 && f[1] == "trap") lines.Add($"Catch it in a Crab Pot ({f[4]} water)");
            else if (f.Length > 7)
            {
                var t = f[5].Split(' ');
                var times = new List<string>();
                for (int i = 0; i + 1 < t.Length; i += 2) times.Add($"{Clock(t[i])}-{Clock(t[i + 1])}");
                var weather = f[7] == "both" ? "any weather" : f[7] + " weather";
                lines.Add($"Biting: {string.Join(", ", times)}, {weather}");
            }
        });

        Safe(() =>
        {
            foreach (var pair in DataLoader.FarmAnimals(content))
                if ((pair.Value.ProduceItemIds?.Any(p => Same(p.ItemId, id)) ?? false) ||
                    (pair.Value.DeluxeProduceItemIds?.Any(p => Same(p.ItemId, id)) ?? false))
                    lines.Add("Produced by your " + Finder.Prettify(pair.Key));
        });

        Safe(() =>
        {
            var machines = new List<string>();
            foreach (var pair in DataLoader.Machines(content))
                if (pair.Value.OutputRules?.Any(r => r.OutputItem?.Any(o => Same(o.ItemId, id)) == true) == true)
                    machines.Add(ItemRegistry.GetDataOrErrorItem(pair.Key).DisplayName);
            if (machines.Count > 0) lines.Add("Made by: " + string.Join(", ", machines.Distinct()));
        });

        Safe(() =>
        {
            Recipe(lines, id, CraftingRecipe.cookingRecipes, "Cook it with", cooking: true);
            Recipe(lines, id, CraftingRecipe.craftingRecipes, "Craft it with", cooking: false);
        });

        if (lines.Count == 0 || (lines.Count == 1 && lines[0].StartsWith("You have it")))
            lines.Add("No shop, crop, forage, fishing or recipe listed. Try monsters, chests, quests or events.");

        Safe(() =>
        {
            if (!id.StartsWith("(O)")) return;
            var item = ItemRegistry.Create(id);
            var lovers = new List<string>();
            Utility.ForEachVillager(npc =>
            {
                if (npc.CanSocialize && Game1.NPCGiftTastes.ContainsKey(npc.Name) && npc.getGiftTasteForThisItem(item) == NPC.gift_taste_love)
                    lovers.Add(npc.displayName);
                return true;
            });
            if (lovers.Count > 0) lines.Add("Loved by: " + string.Join(", ", lovers.Distinct()));
        });

        return lines;
    }

    static void Recipe(List<string> lines, string id, IDictionary<string, string> recipes, string verb, bool cooking)
    {
        foreach (var raw in recipes.Values)
        {
            var f = raw.Split('/');
            if (f.Length < 3) continue;
            var output = f[2].Split(' ')[0];
            bool big = !cooking && f.Length > 3 && f[3].Equals("true", StringComparison.OrdinalIgnoreCase);
            var outputId = output.StartsWith('(') ? output : (big ? "(BC)" : "(O)") + output;
            if (outputId != id) continue;
            var parts = f[0].Split(' ', StringSplitOptions.RemoveEmptyEntries);
            var needs = new List<string>();
            for (int i = 0; i + 1 < parts.Length; i += 2)
                needs.Add($"{parts[i + 1]} {IngredientName(parts[i])}");
            lines.Add($"{verb}: {string.Join(", ", needs)}");
            return;
        }
    }

    static string IngredientName(string id) => id switch
    {
        "-4" => "any fish", "-5" => "any egg", "-6" => "any milk",
        _ => ItemRegistry.GetData(id)?.DisplayName ?? "ingredient"
    };

    /// <summary>600 -> 6am, 2600 -> 2am.</summary>
    static string Clock(string time)
    {
        if (!int.TryParse(time, out int t)) return time;
        int h = t / 100 % 24;
        return $"{(h % 12 == 0 ? 12 : h % 12)}{(h < 12 ? "am" : "pm")}";
    }
}
