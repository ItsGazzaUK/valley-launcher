using HarmonyLib;
using Microsoft.Xna.Framework;
using StardewValley;
using StardewValley.Monsters;
using StardewValley.TerrainFeatures;
using SObject = StardewValley.Object;

namespace ValleyFinder;

/// <summary>
/// Items the player makes up: a name, a look and any mix of powers. The powers work while the item is
/// in the backpack; the click power while it is in hand. They are ordinary game objects with notes on
/// them, so without the mod they are just the item they look like.
/// </summary>
public class Relics
{
    const string PowersKey = "GazzaUK.ValleyFinder/Powers", ClickKey = "GazzaUK.ValleyFinder/Click",
        LightId = "GazzaUK.ValleyFinder_Glow", BuffPrefix = "GazzaUK.ValleyFinder_Relic";

    public static readonly (string Id, string Name)[] Passive =
    {
        ("Speed", "Super speed"), ("Magnet", "Item magnet"), ("Luck", "Super luck"), ("Mighty", "Mighty (hit + defence)"),
        ("Energy", "Endless energy"), ("Healing", "Healing"), ("Glow", "Glow in the dark"), ("Ghost", "Walk through walls"),
        ("GreenThumb", "Waters crops near you"), ("TimeStop", "Stops time")
    };

    public static readonly (string Id, string Name, string How)[] Clicks =
    {
        ("", "None", ""), ("Blink", "Blink", "jump to where you click"), ("Lightning", "Lightning", "strike monsters where you click"),
        ("Grow", "Instant grow", "ripen the crops where you click"), ("Fireworks", "Fireworks", "a burst where you click")
    };

    public static readonly string[] Looks =
    {
        "(O)74", "(O)72", "(O)64", "(O)60", "(O)62", "(O)82", "(O)84", "(O)797", "(O)373", "(O)103",
        "(O)126", "(O)123", "(O)125", "(O)104", "(O)111", "(O)107", "(O)578", "(O)166", "(O)446", "(O)787"
    };

    HashSet<string> _active = new();
    readonly HashSet<string> _eaten = new();
    int _cooldown;
    bool _ghosting;
    Vector2 _safe;
    string _safeAt;

    static Farmer Me => Game1.player;

    public bool Has(string power) => _active.Contains(power);

    public Relics(string modId, Action<string> warn)
    {
        try
        {
            new Harmony(modId).Patch(AccessTools.Method(typeof(SObject), nameof(SObject.getDescription)),
                postfix: new HarmonyMethod(typeof(Relics), nameof(Describe)));
        }
        catch (Exception ex) { warn("Made items won't list their powers: " + ex.Message); }
    }

    // ---------------------------------------------------------------- making

    public static bool IsRelic(Item item) => item != null && (item.modData.ContainsKey(PowersKey) || item.modData.ContainsKey(ClickKey)
        || item.modData.ContainsKey(Kitchen.DishKey));

    /// <summary>Powers from an invented dish: they last until the day is over.</summary>
    public void Feed(IEnumerable<string> powers)
    {
        _eaten.UnionWith(powers);
        Collect();
    }

    public void ClearMeals() => _eaten.Clear();

    /// <summary>The game reads [ ] and % in a name as codes of its own.</summary>
    static string Clean(string name) => new string((name ?? "").Where(c => c is not ('[' or ']' or '%')).ToArray()).Trim();

    public static SObject Create(string name, string look, IEnumerable<string> powers, string click)
    {
        var item = ItemRegistry.Create<SObject>(look);
        name = Clean(name);
        if (name == "") name = "Magic " + item.DisplayName;
        item.displayNameFormat = name;
        // a name of its own, so it never merges into a stack of ordinary ones
        item.Name = $"{name} {Guid.NewGuid():N}";
        item.modData[PowersKey] = string.Join(",", powers);
        if (!string.IsNullOrEmpty(click)) item.modData[ClickKey] = click;
        return item;
    }

    public static void Give(Item item)
    {
        var over = Me.addItemToInventory(item);
        if (over != null) Game1.createItemDebris(over, Me.getStandingPosition(), -1);
    }

    static IEnumerable<string> PowersOf(Item item)
        => item.modData.TryGetValue(PowersKey, out var text) ? text.Split(',', StringSplitOptions.RemoveEmptyEntries) : Array.Empty<string>();

    static string ClickOf(Item item) => item != null && item.modData.TryGetValue(ClickKey, out var click) ? click : "";

    static void Describe(SObject __instance, ref string __result)
    {
        if (!IsRelic(__instance)) return;
        var lines = new List<string>();
        if (__instance.modData.TryGetValue(Kitchen.DishKey, out var meal))
            lines.Add("Eat it for: " + string.Join(", ", meal.Split(',').Select(id => Passive.FirstOrDefault(p => p.Id == id).Name).Where(n => n != null))
                + ". Lasts until you sleep.");
        var names = PowersOf(__instance).Select(id => Passive.FirstOrDefault(p => p.Id == id).Name).Where(n => n != null).ToList();
        if (names.Count > 0) lines.Add("While you carry it: " + string.Join(", ", names) + ".");
        var click = Clicks.FirstOrDefault(c => c.Id == ClickOf(__instance));
        if (!string.IsNullOrEmpty(click.Id)) lines.Add($"Hold it and left click to {click.How}.");
        __result = Game1.parseText(string.Join(" ", lines), Game1.smallFont, 340);
    }

    // ---------------------------------------------------------------- powers that stay on

    public void Update()
    {
        if (_cooldown > 0) _cooldown--;
        if (Game1.ticks % 10 == 0) Collect();

        bool free = !Game1.eventUp;
        Boosts.Keep(BuffPrefix + "Speed", free && Has("Speed"), "Super speed", e => e.Speed.Value = 3);
        Boosts.Keep(BuffPrefix + "Magnet", free && Has("Magnet"), "Item magnet", e => e.MagneticRadius.Value = 384);
        Boosts.Keep(BuffPrefix + "Luck", free && Has("Luck"), "Super luck", e => e.LuckLevel.Value = 7);
        Boosts.Keep(BuffPrefix + "Mighty", free && Has("Mighty"), "Mighty", e => { e.AttackMultiplier.Value = 0.75f; e.Defense.Value = 12; });

        if (Has("Energy") && Me.Stamina < Me.MaxStamina)
        {
            Me.Stamina = Me.MaxStamina;
            Me.exhausted.Value = false;
        }
        if (Has("Healing") && Game1.ticks % 60 == 0 && Game1.shouldTimePass() && Me.health < Me.maxHealth)
            Me.health = Math.Min(Me.maxHealth, Me.health + 5);
        if (Has("TimeStop")) Game1.gameTimeInterval = 0;
        if (Has("GreenThumb") && Game1.ticks % 20 == 0) WaterAround();
        Glow();
        Ghost();
    }

    /// <summary>Gather the powers of everything carried or worn.</summary>
    public void Collect()
    {
        var found = new HashSet<string>(_eaten);
        foreach (var item in Me.Items.Concat(new Item[] { Me.hat.Value, Me.boots.Value, Me.leftRing.Value, Me.rightRing.Value }))
            if (item != null && item.modData.ContainsKey(PowersKey))
                found.UnionWith(PowersOf(item));
        _active = found;
    }

    static void WaterAround()
    {
        var location = Game1.currentLocation;
        for (int x = -2; x <= 2; x++)
            for (int y = -2; y <= 2; y++)
                if (location.terrainFeatures.TryGetValue(Me.Tile + new Vector2(x, y), out var f) && f is HoeDirt { crop: not null } dirt && dirt.needsWatering())
                    dirt.state.Value = HoeDirt.watered;
    }

    void Glow()
    {
        if (!Has("Glow"))
        {
            Game1.currentLightSources.Remove(LightId);
            return;
        }
        var at = Me.getStandingPosition() + new Vector2(0f, -32f);
        if (Game1.currentLightSources.TryGetValue(LightId, out var light)) light.position.Value = at;
        else Game1.currentLightSources[LightId] = new LightSource(LightId, 1, at, 5f, new Color(0, 60, 120));
    }

    /// <summary>
    /// Walking through walls. A spot that was safe to stand on is remembered, so losing the power
    /// inside a wall or off the edge puts the farmer back instead of leaving them stuck.
    /// </summary>
    void Ghost()
    {
        var location = Game1.currentLocation;
        bool wanted = Has("Ghost") && !Game1.eventUp;
        if (!wanted)
        {
            if (!_ghosting) return;
            _ghosting = false;
            Me.ignoreCollisions = false;
            if (_safeAt == location.NameOrUniqueName && Blocked(location, Me.Position)) Me.Position = _safe;
            return;
        }
        if (_safeAt != location.NameOrUniqueName || !Blocked(location, Me.Position))
        {
            _safe = Me.Position;
            _safeAt = location.NameOrUniqueName;
        }
        _ghosting = true;
        Me.ignoreCollisions = true;
        var layer = location.map.Layers[0];
        Me.Position = new Vector2(Math.Clamp(Me.Position.X, 0f, (layer.LayerWidth - 1) * 64f), Math.Clamp(Me.Position.Y, 0f, (layer.LayerHeight - 1) * 64f));
    }

    /// <summary>
    /// Whether standing here would be inside something. The game's own collision test lets the farmer
    /// move out of whatever they already overlap, so the tiles are looked at directly.
    /// </summary>
    static bool Blocked(GameLocation location, Vector2 position)
    {
        var box = Me.GetBoundingBox();
        box.Offset((int)(position.X - Me.Position.X), (int)(position.Y - Me.Position.Y));
        var layer = location.map.Layers[0];
        if (box.Left < 0 || box.Top < 0 || box.Right >= layer.LayerWidth * 64 || box.Bottom >= layer.LayerHeight * 64) return true;
        const CollisionMask solid = CollisionMask.All & ~(CollisionMask.Farmers | CollisionMask.Characters);
        for (int x = box.Left / 64; x <= (box.Right - 1) / 64; x++)
            for (int y = box.Top / 64; y <= (box.Bottom - 1) / 64; y++)
                if (location.IsTileBlockedBy(new Vector2(x, y), solid, CollisionMask.All)
                    || location.isWaterTile(x, y) && location.getTileIndexAt(x, y, "Buildings") == -1)
                    return true;
        return false;
    }

    // ---------------------------------------------------------------- click powers

    /// <summary>Use the held item's click power on a tile. Returns true if it had one.</summary>
    public bool Use(Vector2 tile)
    {
        var click = ClickOf(Me.CurrentItem);
        if (click == "") return false;
        if (_cooldown > 0 || Game1.eventUp) return true;
        _cooldown = 30;
        var location = Game1.currentLocation;
        var middle = tile * 64f + new Vector2(32f, 32f);
        switch (click)
        {
            case "Blink":
                var target = tile * 64f;
                if (Blocked(location, target)) { Game1.showRedMessage("You can't stand there."); break; }
                Game1.playSound("wand");
                Utility.addSprinklesToLocation(location, (int)Me.Tile.X, (int)Me.Tile.Y, 1, 1, 400, 40, Color.MediumPurple);
                Me.Position = target;
                Utility.addSprinklesToLocation(location, (int)tile.X, (int)tile.Y, 1, 1, 400, 40, Color.MediumPurple);
                break;
            case "Lightning":
                Utility.drawLightningBolt(middle + new Vector2(0f, 32f), location);
                Game1.playSound("thunder_small");
                // only monsters: crops, trees and placed things are left alone
                if (location.characters.Any(c => c is Monster))
                    location.damageMonster(new Rectangle((int)middle.X - 96, (int)middle.Y - 96, 192, 192), 60, 100, false, Me, isProjectile: true);
                break;
            case "Grow":
                int grown = 0;
                for (int x = -1; x <= 1; x++)
                    for (int y = -1; y <= 1; y++)
                        if (location.terrainFeatures.TryGetValue(tile + new Vector2(x, y), out var f) && f is HoeDirt { crop: { dead.Value: false } crop } && !crop.fullyGrown.Value)
                        {
                            crop.growCompletely();
                            grown++;
                        }
                Game1.playSound(grown > 0 ? "yoba" : "cancel");
                Utility.addSprinklesToLocation(location, (int)tile.X, (int)tile.Y, 3, 3, 600, 40, Color.LimeGreen);
                break;
            case "Fireworks":
                Game1.playSound("firework");
                foreach (var (offset, colour) in new[] { (new Vector2(0, 0), Color.Gold), (new Vector2(-2, -1), Color.DeepPink), (new Vector2(2, -1), Color.DeepSkyBlue) })
                    Utility.addSprinklesToLocation(location, (int)(tile.X + offset.X), (int)(tile.Y + offset.Y), 3, 3, 900, 30, colour);
                break;
        }
        return true;
    }

    public void Reset()
    {
        _active = new();
        _eaten.Clear();
        _ghosting = false;
        _safeAt = null;
        _cooldown = 0;
    }

    /// <summary>Before the game saves: nothing temporary may be left on the farmer.</summary>
    public void Pause()
    {
        _active = new();
        Glow();
        Ghost();
    }
}
