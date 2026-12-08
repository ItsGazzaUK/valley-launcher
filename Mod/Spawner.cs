using StardewValley;

namespace ValleyFinder;

/// <summary>Makes any item the game (or a mod) knows about and hands it to the farmer.</summary>
public static class Spawner
{
    public record Entry(string Id, string Name, string Kind, bool HasQuality);

    static List<Entry> _all;

    public static readonly (string Name, int Value)[] Qualities = { ("Normal", 0), ("Silver", 1), ("Gold", 2), ("Iridium", 4) };
    public static readonly int[] Amounts = { 1, 5, 25, 100, 999 };

    static string KindName(string type) => type switch
    {
        "(O)" => "Item", "(BC)" => "Machine or big object", "(F)" => "Furniture", "(W)" => "Weapon", "(B)" => "Boots",
        "(H)" => "Hat", "(S)" => "Shirt", "(P)" => "Trousers", "(T)" => "Tool", "(TR)" => "Trinket",
        "(WP)" => "Wallpaper", "(FL)" => "Flooring", "(M)" => "Mannequin", _ => "Other"
    };

    /// <summary>Called when a save loads, because mods can add items.</summary>
    public static void Reset() => _all = null;

    static List<Entry> All()
    {
        if (_all != null) return _all;
        var found = new List<(Entry Entry, bool Litter)>();
        foreach (var type in ItemRegistry.ItemTypes)
            foreach (var id in type.GetAllIds())
            {
                var data = ItemRegistry.GetData(type.Identifier + id);
                if (data == null || string.IsNullOrWhiteSpace(data.DisplayName)) continue;
                // rocks, twigs and weeds share names with the real materials
                bool litter = type.Identifier == "(O)" && (data.Category == StardewValley.Object.litterCategory || data.Category == 0 || data.Category == -2);
                bool quality = type.Identifier == "(O)" && data.Category is -4 or -5 or -6 or -18 or -26 or -75 or -79 or -80 or -81 or -7 or -14;
                found.Add((new Entry(data.QualifiedItemId, data.DisplayName, KindName(type.Identifier), quality), litter));
            }
        return _all = found.GroupBy(f => (f.Entry.Kind, f.Entry.Name))
            .Select(g => g.OrderBy(f => f.Litter ? 1 : 0).First().Entry)
            .OrderBy(e => e.Name.Length > 0 && e.Name[0] < 128 && char.IsLetterOrDigit(e.Name[0]) ? 0 : 1)
            .ThenBy(e => e.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    public static List<Entry> Search(string query)
        => All().Where(e => Finder.Match(e.Name, query))
            .OrderBy(e => Finder.Rank(e.Name, query))
            .ThenBy(e => e.Kind == "Item" ? 0 : 1)
            .ToList(); // a stable sort, so ties stay alphabetical

    /// <summary>Puts the items in the backpack; whatever doesn't fit lands at your feet.</summary>
    public static string Give(Entry entry, int amount, int quality)
    {
        int made = 0, dropped = 0;
        int left = amount;
        while (left > 0)
        {
            var item = ItemRegistry.Create(entry.Id, 1, entry.HasQuality ? quality : 0, allowNull: true);
            if (item == null) return "The game couldn't make that one.";
            int stack = Math.Min(left, Math.Max(1, item.maximumStackSize()));
            item.Stack = stack;
            left -= stack;

            var over = Game1.player.addItemToInventory(item);
            made += stack;
            if (over != null)
            {
                Game1.createItemDebris(over, Game1.player.getStandingPosition(), -1);
                dropped += over.Stack;
            }
            // things that don't stack would otherwise bury the farm
            if (item.maximumStackSize() <= 1 && made >= 12) break;
        }
        return $"Got {made} {entry.Name}" + (dropped > 0 ? $" ({dropped} at your feet - backpack full)." : ".");
    }
}
