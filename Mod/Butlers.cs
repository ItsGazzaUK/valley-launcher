using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using StardewValley;
using StardewValley.Buildings;
using StardewValley.Characters;
using StardewValley.GameData.FarmAnimals;
using StardewValley.Locations;
using StardewValley.Objects;
using StardewValley.TerrainFeatures;
using StardewValley.Tools;
using SObject = StardewValley.Object;

namespace ValleyFinder;

/// <summary>
/// Butlers (Junimos, animals or villagers): each follows the farmer or stays at a post, and does whichever jobs are switched on.
/// They are only ever drawn, never added to the world; the choices are kept in the save.
/// </summary>
public class Butlers
{
    const string ListKey = "GazzaUK.ValleyFinder/Butlers", OldKey = "GazzaUK.ValleyFinder/Butler";
    public const int Limit = 6;

    /// <summary>In the order a butler gets to them.</summary>
    public static readonly (string Id, string Name)[] Jobs =
    {
        ("Drops", "Pick up drops"), ("Harvest", "Harvest crops"), ("Produce", "Collect eggs, milk and wool"), ("Machines", "Empty machines"),
        ("Forage", "Gather forage"), ("Water", "Water crops"), ("Plant", "Plant my seeds"), ("Feed", "Feed the animals"), ("Pet", "Pet animals"),
        ("Doors", "Open and shut barn doors"), ("Clear", "Clear weeds, twigs and stones")
    };

    public static readonly (string Name, Color Tint)[] Colours =
    {
        ("Blue", new Color(90, 200, 255)), ("Green", new Color(120, 220, 70)), ("Pink", new Color(255, 130, 200)),
        ("Gold", new Color(255, 205, 60)), ("Purple", new Color(190, 120, 255)), ("Red", new Color(255, 95, 85))
    };

    /// <summary>How far from the farmer (or its post) one will go for a job, in squares.</summary>
    public static readonly (string Name, int Squares)[] Reaches = { ("Near", 6), ("Wide", 14), ("Whole map", 1000) };

    // where each following butler walks, so they don't stand on top of one another
    static readonly Vector2[] Places = { new(104, 24), new(-104, 24), new(104, -72), new(-104, -72), new(0, 112), new(0, -128) };
    // the plain rocks; ore, gems and geodes are left for the farmer
    static readonly HashSet<string> PlainStones = new() { "343", "450", "668", "670" };

    public class Butler
    {
        public int Colour { get; set; }
        /// <summary>What it looks like: an animal, or "Villager:" and a name.</summary>
        public string Look { get; set; } = "Junimo";
        public bool Stays { get; set; }
        public string Where { get; set; }
        public int X { get; set; }
        public int Y { get; set; }
        public int Reach { get; set; }
        /// <summary>Loot goes into chests unless this is set.</summary>
        public bool ToBackpack { get; set; }
        /// <summary>A chest picked for this one's loot, if any.</summary>
        public string ChestWhere { get; set; }
        public int ChestX { get; set; }
        public int ChestY { get; set; }
        /// <summary>Breaks are taken unless this is set.</summary>
        public bool NoBreaks { get; set; }
        public HashSet<string> Jobs { get; set; } = new() { "Drops", "Water" };

        [JsonIgnore] public Companions.Follower Body { get; } = new();
        [JsonIgnore] public Dictionary<string, int> Done { get; } = new();
        [JsonIgnore] public Task Task;
        [JsonIgnore] public int Rest, Busy;
        [JsonIgnore] public Pastime Break;
        [JsonIgnore] public int Idle, Left;
        [JsonIgnore] public Vector2 Spot;

        public int Count(string job) => Done.TryGetValue(job, out int n) ? n : 0;
    }

    /// <summary>What a butler with nothing to do is up to.</summary>
    public enum Pastime { None, Nap, Stroll, Music, Visit }

    /// <summary>How long without work before a break, in ticks.</summary>
    public const int BreakAfter = 480;

    /// <summary>One thing to go and do.</summary>
    public record Task(string Job, Vector2 Tile, object Thing);

    /// <summary>Takes what a harvest gives, the way a junimo from a hut does, so the farmer isn't made to act it out.</summary>
    class Hands : JunimoHarvester
    {
        readonly Action<Item> _take;

        public Hands(Action<Item> take) => _take = take;

        public override void tryToAddItemToHut(Item i) => _take(i);
    }

    List<Butler> _all;
    // things one butler is already seeing to, and things none of them could manage just now
    readonly HashSet<object> _claimed = new(), _failed = new();

    static Farmer Me => Game1.player;

    public List<Butler> All
    {
        get
        {
            if (_all != null) return _all;
            _all = new List<Butler>();
            if (Me.modData.TryGetValue(ListKey, out var text))
            {
                try { _all = JsonSerializer.Deserialize<List<Butler>>(text) ?? new(); }
                catch (JsonException) { }
            }
            // the single butler of earlier versions carries over
            else if (Me.modData.TryGetValue(OldKey, out var old) && old == "1") _all.Add(new Butler());
            return _all;
        }
    }

    public void Save()
    {
        Me.modData.Remove(OldKey);
        if (All.Count == 0) Me.modData.Remove(ListKey);
        else Me.modData[ListKey] = JsonSerializer.Serialize(All);
    }

    public Butler Add(string look = "Junimo", int? colour = null)
    {
        if (All.Count >= Limit) return null;
        var butler = new Butler { Look = look, Colour = colour ?? Enumerable.Range(0, Colours.Length).FirstOrDefault(c => All.All(b => b.Colour != c)) };
        All.Add(butler);
        Save();
        return butler;
    }

    public void Become(Butler butler, string look, int? colour)
    {
        butler.Look = look;
        if (colour is { } c) butler.Colour = c;
        Save();
    }

    // ---------------------------------------------------------------- who they look like

    static readonly Dictionary<string, CritterKind> _villagers = new();

    /// <summary>Junimos and slimes come in any of the butler colours.</summary>
    public static bool Coloured(string look) => look is "Junimo" or "Slime";

    /// <summary>A villager's own pictures, laid out like an animal's: down, right, up, left.</summary>
    public static CritterKind VillagerKind(NPC npc)
        => new("Villager:" + npc.Name, npc.displayName, npc.Sprite.textureName.Value, 16, 32, false, CritterShape.Sheet, Color.White);

    public static CritterKind KindOf(string look, int colour)
    {
        if (look != null && look.StartsWith("Villager:"))
        {
            if (!_villagers.TryGetValue(look, out var villager))
            {
                var npc = Game1.getCharacterFromName(look["Villager:".Length..]);
                if (npc?.Sprite?.textureName.Value != null) _villagers[look] = villager = VillagerKind(npc);
            }
            if (villager != null) return villager;
        }
        // anything that's gone (a removed mod's animal, say) turns back into a Junimo
        var kind = Critters.Find(look) ?? Critters.Find("Junimo");
        return kind != null && Coloured(kind.Id) ? kind with { Tint = Colours[colour % Colours.Length].Tint } : kind;
    }

    public static string NameOf(Butler butler)
        => Coloured(butler.Look) ? $"{Colours[butler.Colour % Colours.Length].Name} {butler.Look.ToLowerInvariant()}"
            : KindOf(butler.Look, butler.Colour)?.Name ?? butler.Look;

    public void Remove(Butler butler)
    {
        Drop(butler);
        All.Remove(butler);
        Save();
    }

    /// <summary>Post a butler where the farmer is standing. Returns why not, or null.</summary>
    public string StayHere(Butler butler) => StayAt(butler, Me.Tile);

    /// <summary>Post a butler on a square of the map being looked at.</summary>
    public string StayAt(Butler butler, Vector2 tile)
    {
        if (!PlaceAnywhere.AllowedHere(Game1.currentLocation)) return "It can't stay in a place like this - it gets rebuilt.";
        Drop(butler);
        butler.Stays = true;
        butler.Where = Game1.currentLocation.NameOrUniqueName;
        butler.X = (int)tile.X;
        butler.Y = (int)tile.Y;
        butler.Body.Where = null;
        Save();
        return null;
    }

    public void Follow(Butler butler)
    {
        Drop(butler);
        butler.Stays = false;
        butler.Body.Where = null;
        Save();
    }

    public void Toggle(Butler butler, string job)
    {
        if (!butler.Jobs.Remove(job)) butler.Jobs.Add(job);
        Drop(butler);
        _failed.Clear();
        Save();
    }

    void Drop(Butler butler)
    {
        if (butler.Task != null) _claimed.Remove(Claim(butler.Task, butler.Body.Where));
        butler.Task = null;
        butler.Busy = 0;
    }

    static object Claim(Task task, string where) => task.Thing ?? (object)(where, task.Tile);

    // ---------------------------------------------------------------- pointing at the map

    public enum Pointing { None, Post, Chest }

    public Pointing Choosing { get; private set; }
    Butler _choosingFor;

    public void Choose(Butler butler, Pointing what)
    {
        _choosingFor = butler;
        Choosing = what;
    }

    public void StopChoosing()
    {
        _choosingFor = null;
        Choosing = Pointing.None;
    }

    static Chest ChestAt(GameLocation location, Vector2 tile)
        => location.objects.TryGetValue(tile, out var o) && o is Chest chest && Usable(chest) ? chest : null;

    /// <summary>A click while choosing. Returns why it can't be that square, or null when it's done.</summary>
    public string Point(Vector2 tile)
    {
        if (_choosingFor == null || !All.Contains(_choosingFor)) { StopChoosing(); return null; }
        if (Choosing == Pointing.Post)
        {
            var building = Game1.currentLocation.getBuildingAt(tile);
            var why = building?.GetIndoors() != null && !building.isCabin ? SendInto(_choosingFor, building) : StayAt(_choosingFor, tile);
            if (why != null) return why;
        }
        else
        {
            if (ChestAt(Game1.currentLocation, tile) == null) return "Click on one of your chests.";
            _choosingFor.ChestWhere = Game1.currentLocation.NameOrUniqueName;
            _choosingFor.ChestX = (int)tile.X;
            _choosingFor.ChestY = (int)tile.Y;
            _choosingFor.ToBackpack = false;
            _failed.Clear();
            Save();
        }
        StopChoosing();
        return null;
    }

    public void NearestChest(Butler butler)
    {
        butler.ChestWhere = null;
        Save();
    }

    /// <summary>While choosing: the square under the mouse, and how far the butler would work from it.</summary>
    public void DrawChoosing(SpriteBatch b, Vector2 tile)
    {
        var corner = Game1.GlobalToLocal(Game1.viewport, tile * 64f);
        var box = new Rectangle((int)corner.X, (int)corner.Y, 64, 64);
        bool ok = Choosing == Pointing.Post || ChestAt(Game1.currentLocation, tile) != null;
        var colour = ok ? Color.LimeGreen : Color.Red;
        if (Choosing == Pointing.Post && _choosingFor != null)
        {
            int reach = Reaches[Math.Clamp(_choosingFor.Reach, 0, Reaches.Length - 1)].Squares;
            if (reach < 100)
            {
                var area = new Rectangle(box.X - reach * 64, box.Y - reach * 64, (reach * 2 + 1) * 64, (reach * 2 + 1) * 64);
                ValleyFinder.Draw.Rect(b, area, Colours[_choosingFor.Colour % Colours.Length].Tint * 0.12f);
                ValleyFinder.Draw.Border(b, area, Colours[_choosingFor.Colour % Colours.Length].Tint, 3);
            }
        }
        ValleyFinder.Draw.Rect(b, box, colour * 0.3f);
        ValleyFinder.Draw.Border(b, box, colour, 3);
    }

    // ---------------------------------------------------------------- chests

    // shipping bins and the like would send things away rather than keep them
    static bool Usable(Chest chest)
        => chest.playerChest.Value && chest.SpecialChestType is Chest.SpecialChestTypes.None or Chest.SpecialChestTypes.BigChest;

    static bool HasRoom(Chest chest, Item item)
    {
        var items = chest.GetItemsForPlayer();
        return items.Count(i => i != null) < chest.GetActualCapacity()
            || items.Any(i => i != null && i.canStackWith(item) && i.Stack < i.maximumStackSize());
    }

    /// <summary>Where a butler may put things: its own chest, then those here from nearest, then anywhere on the farm.</summary>
    IEnumerable<Chest> Chests(Butler butler, GameLocation location)
    {
        if (butler.ChestWhere != null && Game1.getLocationFromName(butler.ChestWhere) is { } own
            && ChestAt(own, new Vector2(butler.ChestX, butler.ChestY)) is { } picked)
            yield return picked;
        var near = butler.Stays ? new Vector2(butler.X, butler.Y) : butler.Body.Feet / 64f;
        foreach (var pair in location.objects.Pairs.Where(p => p.Value is Chest c && Usable(c)).OrderBy(p => Vector2.DistanceSquared(p.Key, near)).ToList())
            yield return (Chest)pair.Value;
        var farm = Game1.getFarm();
        var homes = new[] { (GameLocation)farm, Utility.getHomeOfFarmer(Me) }.Concat(farm.buildings.Select(b => b.GetIndoors())).Where(l => l != null && l != location).Distinct();
        foreach (var place in homes)
            foreach (var chest in place.objects.Values.OfType<Chest>().Where(Usable).ToList())
                yield return chest;
    }

    // tools and quest things stay with the farmer
    static bool StaysWithMe(Item item) => item is Tool || item is SObject o && o.questItem.Value;

    bool CanStore(Butler butler, GameLocation location, Item item)
    {
        if (item == null) return true;
        if (StaysWithMe(item)) return Me.couldInventoryAcceptThisItem(item);
        bool room = butler.ToBackpack && Me.couldInventoryAcceptThisItem(item) || Chests(butler, location).Any(c => HasRoom(c, item));
        if (!room && Game1.ticks - _warned > 3600)
        {
            _warned = Game1.ticks;
            Game1.addHUDMessage(new HUDMessage("Your butlers need a chest with room for their loot.", HUDMessage.error_type));
        }
        return room;
    }

    int _warned = -3600;

    /// <summary>Put something away: in chests, or the backpack if that's what this butler was told.</summary>
    void Store(Butler butler, GameLocation location, Vector2 at, Item item)
    {
        var left = butler.ToBackpack || StaysWithMe(item) ? Me.addItemToInventory(item) : item;
        if (left != null && !StaysWithMe(left))
            foreach (var chest in Chests(butler, location))
            {
                left = chest.addItem(left);
                if (left == null) return;
            }
        if (left == null) return;
        // more than there was room for: keep it safe rather than lose it
        left = Me.addItemToInventory(left);
        if (left != null) Game1.createItemDebris(left, Feet(at), -1, location);
    }

    /// <summary>
    /// For things the game only knows how to hand to the farmer: set the backpack aside, let the game
    /// give it, take what arrived and put the backpack back, all in the same instant.
    /// </summary>
    static List<Item> Receive(Action give)
    {
        var items = Me.Items;
        var mine = items.ToList();
        for (int i = 0; i < items.Count; i++) items[i] = null;
        var got = new List<Item>();
        try { give(); }
        finally
        {
            got.AddRange(items.Where(i => i != null));
            for (int i = 0; i < items.Count; i++) items[i] = i < mine.Count ? mine[i] : null;
        }
        return got;
    }

    // ---------------------------------------------------------------- every tick

    public void Update()
    {
        if (Game1.eventUp || Game1.activeClickableMenu != null) return;
        // try again now and then: a full backpack gets emptied
        if (Game1.ticks % 1800 == 0) _failed.Clear();
        for (int i = 0; i < All.Count; i++)
        {
            var butler = All[i];
            var location = butler.Stays ? Game1.getLocationFromName(butler.Where) : Game1.currentLocation;
            if (location == null) continue;
            if (!butler.Stays) KeepUp(butler, i);
            else if (butler.Body.Where != butler.Where)
            {
                butler.Body.Where = butler.Where;
                butler.Body.Feet = Feet(new Vector2(butler.X, butler.Y));
            }
            Work(butler, i, location);
        }
    }

    /// <summary>
    /// A following butler appears beside the farmer after a door, or when left far behind. How far that is
    /// depends on how far it's allowed to go for a job, or it would be pulled back before it got there.
    /// </summary>
    void KeepUp(Butler butler, int index)
    {
        var here = Game1.currentLocation.NameOrUniqueName;
        int reach = Reaches[Math.Clamp(butler.Reach, 0, Reaches.Length - 1)].Squares;
        float leash = reach >= 100 ? float.MaxValue : reach * 64f * 1.5f + 400f;
        if (butler.Body.Where == here && Vector2.Distance(butler.Body.Feet, Me.getStandingPosition()) <= leash) return;
        Drop(butler);
        butler.Body.Where = here;
        butler.Body.Feet = Me.getStandingPosition() + Places[index % Places.Length];
    }

    static Vector2 Feet(Vector2 tile) => tile * 64f + new Vector2(32f, 48f);

    void Work(Butler butler, int index, GameLocation location)
    {
        var body = butler.Body;
        if (butler.Rest > 0) butler.Rest--;
        if (butler.Task != null && !StillThere(location, butler.Task)) Drop(butler);
        // spread the looking out, so several butlers don't all search on the same tick
        if (butler.Task == null && butler.Rest == 0 && (Game1.ticks + index * 3) % 18 == 0) Look(butler, location);

        // never stuck on one job: give up after a while
        butler.Busy = butler.Task == null ? 0 : butler.Busy + 1;
        if (butler.Busy > 900)
        {
            _failed.Add(Claim(butler.Task, body.Where));
            Drop(butler);
        }

        if (butler.Task is not { } task)
        {
            Idle(butler, index);
            return;
        }
        butler.Idle = 0;
        butler.Break = Pastime.None;
        var target = task.Thing switch
        {
            Debris d when d.Chunks.Count > 0 => d.Chunks[0].position.Value + new Vector2(32f, 32f),
            FarmAnimal animal => animal.Position + new Vector2(32f, 32f),
            _ => Feet(task.Tile)
        };
        body.StepTo(target, Math.Max(8f, Vector2.Distance(body.Feet, target) / 30f), 24f);
        if (body.Moving) return;

        var claim = Claim(task, body.Where);
        if (Do(butler, location, task))
        {
            butler.Done[task.Job] = butler.Count(task.Job) + 1;
            butler.Rest = 10;
        }
        else _failed.Add(claim);
        Drop(butler);
    }

    // ---------------------------------------------------------------- time off

    Vector2 Home(Butler butler, int index)
        => butler.Stays ? Feet(new Vector2(butler.X, butler.Y)) : Me.getStandingPosition() + Places[index % Places.Length];

    void Idle(Butler butler, int index)
    {
        var body = butler.Body;
        var home = Home(butler, index);
        // a following butler only gets time off while the farmer stands still
        bool free = !butler.NoBreaks && (butler.Stays || !Me.isMoving());
        if (!free)
        {
            butler.Idle = 0;
            butler.Break = Pastime.None;
        }
        else butler.Idle++;
        if (!free || butler.Idle < BreakAfter)
        {
            body.StepTo(home, Math.Max(5f, Vector2.Distance(body.Feet, home) / 20f), 8f);
            return;
        }

        if (butler.Break == Pastime.None || --butler.Left <= 0) NewPastime(butler, home);
        switch (butler.Break)
        {
            case Pastime.Stroll:
                body.StepTo(butler.Spot, 1.5f, 4f);
                // a look round, then somewhere else
                if (!body.Moving && Game1.random.NextDouble() < 0.01) butler.Spot = Near(home, 3);
                break;
            case Pastime.Visit:
                body.StepTo(butler.Spot, 2.5f, 8f);
                break;
            default:
                body.Moving = false;
                break;
        }
    }

    static Vector2 Near(Vector2 home, int squares)
        => home + new Vector2(Game1.random.Next(-squares, squares + 1) * 64f, Game1.random.Next(-squares, squares + 1) * 64f);

    void NewPastime(Butler butler, Vector2 home)
    {
        butler.Left = Game1.random.Next(600, 1200);
        var friends = All.Where(b => b != butler && b.Body.Where == butler.Body.Where && b.Task == null).ToList();
        var next = (Pastime)Game1.random.Next(1, friends.Count > 0 ? 5 : 4);
        butler.Break = next;
        butler.Spot = next == Pastime.Visit ? friends[Game1.random.Next(friends.Count)].Body.Feet + new Vector2(64f, 0f) : Near(home, 3);
    }

    static HoeDirt DirtAt(GameLocation location, Vector2 tile)
    {
        if (location.terrainFeatures.TryGetValue(tile, out var feature) && feature is HoeDirt dirt) return dirt;
        return location.objects.TryGetValue(tile, out var o) && o is IndoorPot pot ? pot.hoeDirt.Value : null;
    }

    // ---------------------------------------------------------------- what needs doing

    static bool Dry(HoeDirt dirt) => dirt?.crop != null && dirt.state.Value == HoeDirt.dry && dirt.needsWatering();

    // ginger has to be dug up with a hoe
    static bool Ripe(HoeDirt dirt)
        => dirt?.crop != null && dirt.readyForHarvest() && !(dirt.crop.forageCrop.Value && dirt.crop.whichForageCrop.Value == "2");

    static bool Full(SObject o)
        => o.bigCraftable.Value && o is not Chest && o is not IndoorPot && o.readyForHarvest.Value && o.heldObject.Value is { } held && held is not Chest;

    static bool Forage(SObject o) => o.IsSpawnedObject && o.isForage();

    static bool Rubbish(SObject o) => !o.IsSpawnedObject && (o.IsWeeds() || o.IsTwig() || o.IsBreakableStone() && PlainStones.Contains(o.ItemId));

    /// <summary>Things lying about that may be taken: not what was thrown out on purpose.</summary>
    static bool Loose(Debris d)
        => (d.item != null || d.itemId.Value != null) && d.Chunks.Count > 0
           && d.debrisType.Value is not (Debris.DebrisType.CHUNKS or Debris.DebrisType.ARCHAEOLOGY)
           && d.DroppedByPlayerID.Value != Me.UniqueMultiplayerID;

    /// <summary>A seed that will grow here, and the list it's in: the butler's own chest first, then the backpack.</summary>
    static (Item Seed, IList<Item> From) Seed(Butler butler, GameLocation location, HoeDirt dirt)
    {
        if (dirt == null || dirt.crop != null) return default;
        if (!location.IsGreenhouse && !(location.GetData()?.CanPlantHere ?? location.IsFarm)) return default;
        // a trellis crop must not go in under the farmer's feet
        bool underfoot = location == Game1.currentLocation && Me.GetBoundingBox().Intersects(new Rectangle((int)dirt.Tile.X * 64, (int)dirt.Tile.Y * 64, 64, 64));
        var chest = butler.ChestWhere != null && Game1.getLocationFromName(butler.ChestWhere) is { } own
            ? ChestAt(own, new Vector2(butler.ChestX, butler.ChestY)) : null;
        foreach (var (item, from) in (chest?.GetItemsForPlayer() ?? Enumerable.Empty<Item>()).Select(i => (i, (IList<Item>)chest.GetItemsForPlayer()))
                     .Concat(Me.Items.Select(i => (i, (IList<Item>)Me.Items))))
        {
            if (item is not SObject { Category: SObject.SeedsCategory } seed) continue;
            var id = Crop.ResolveSeedId(seed.ItemId, location);
            if (!Crop.TryGetData(id, out var data) || data.Seasons.Count == 0 || data.IsRaised && underfoot) continue;
            if (location.IsGreenhouse || !location.IsOutdoors || location.SeedsIgnoreSeasonsHere() || data.Seasons.Contains(location.GetSeason()))
                return (seed, from);
        }
        return default;
    }

    IEnumerable<Task> Candidates(Butler butler, string job, GameLocation location)
    {
        switch (job)
        {
            case "Drops":
                return location.debris.Where(Loose).Select(d => new Task(job, d.Chunks[0].position.Value / 64f, d));
            case "Harvest":
                return location.terrainFeatures.Pairs.Where(p => Ripe(p.Value as HoeDirt)).Select(p => new Task(job, p.Key, null));
            case "Water":
                return location.terrainFeatures.Pairs.Where(p => Dry(p.Value as HoeDirt)).Select(p => new Task(job, p.Key, null))
                    .Concat(location.objects.Pairs.Where(p => p.Value is IndoorPot pot && Dry(pot.hoeDirt.Value)).Select(p => new Task(job, p.Key, null)));
            case "Plant":
                return location.terrainFeatures.Pairs.Where(p => p.Value is HoeDirt { crop: null } d && !location.objects.ContainsKey(p.Key) && Seed(butler, location, d).Seed != null)
                    .Select(p => new Task(job, p.Key, null));
            case "Machines":
                return location.objects.Pairs.Where(p => Full(p.Value)).Select(p => new Task(job, p.Key, null));
            case "Forage":
                return location.objects.Pairs.Where(p => Forage(p.Value)).Select(p => new Task(job, p.Key, null));
            case "Clear":
                if (location is MineShaft or VolcanoDungeon) return Enumerable.Empty<Task>();
                return location.objects.Pairs.Where(p => Rubbish(p.Value)).Select(p => new Task(job, p.Key, null));
            case "Pet":
                return location.animals.Values.Where(a => !a.wasPet.Value && !a.wasAutoPet.Value).Select(a => new Task(job, a.Tile, a));
            case "Produce":
                return location.animals.Values.Where(Milkable).Select(a => new Task(job, a.Tile, a))
                    .Concat(location.objects.Pairs.Where(p => LaidThere(location, p.Value) || Grabbed(p.Value) != null).Select(p => new Task(job, p.Key, null)));
            case "Feed":
                if (location is not AnimalHouse house || Hungry(house) is not { } trough) return Enumerable.Empty<Task>();
                return new[] { new Task(job, trough, null) };
            case "Doors":
                return Barns(location).Where(DoorWrong).Select(b => new Task(job, location is AnimalHouse
                    ? new Vector2(butler.X, butler.Y)
                    : new Vector2(b.tileX.Value + b.animalDoor.X, b.tileY.Value + b.animalDoor.Y), b));
            default:
                return Enumerable.Empty<Task>();
        }
    }

    void Look(Butler butler, GameLocation location)
    {
        var anchor = butler.Stays ? new Vector2(butler.X, butler.Y) : Me.Tile;
        int reach = Reaches[Math.Clamp(butler.Reach, 0, Reaches.Length - 1)].Squares;
        foreach (var (job, _) in Jobs)
        {
            if (!butler.Jobs.Contains(job)) continue;
            Task best = null;
            float closest = float.MaxValue;
            foreach (var task in Candidates(butler, job, location))
            {
                if (Math.Abs(task.Tile.X - anchor.X) > reach + 0.9f || Math.Abs(task.Tile.Y - anchor.Y) > reach + 0.9f) continue;
                var claim = Claim(task, butler.Body.Where);
                if (_claimed.Contains(claim) || _failed.Contains(claim)) continue;
                float distance = Vector2.Distance(task.Tile * 64f, butler.Body.Feet);
                if (distance >= closest) continue;
                closest = distance;
                best = task;
            }
            if (best == null) continue;
            butler.Task = best;
            _claimed.Add(Claim(best, butler.Body.Where));
            return;
        }
    }

    static bool StillThere(GameLocation location, Task task) => task.Job switch
    {
        "Drops" => task.Thing is Debris d && d.Chunks.Count > 0 && location.debris.Contains(d),
        "Pet" => task.Thing is FarmAnimal a && !a.wasPet.Value,
        "Produce" => task.Thing is FarmAnimal milk ? Milkable(milk)
            : location.objects.TryGetValue(task.Tile, out var egg) && (LaidThere(location, egg) || Grabbed(egg) != null),
        "Feed" => !location.objects.ContainsKey(task.Tile),
        "Doors" => task.Thing is Building barn && DoorWrong(barn),
        "Water" => Dry(DirtAt(location, task.Tile)),
        "Harvest" => Ripe(DirtAt(location, task.Tile)),
        "Plant" => DirtAt(location, task.Tile) is { crop: null },
        _ => location.objects.ContainsKey(task.Tile)
    };

    // ---------------------------------------------------------------- barns and coops

    // cows, goats and sheep: ready, grown up, and the kind that's milked or sheared
    static bool Milkable(FarmAnimal a)
        => a.currentProduce.Value != null && a.isAdult() && a.GetHarvestType() == FarmAnimalHarvestType.HarvestWithTool;

    /// <summary>Eggs, feathers and the like on a coop floor, and truffles dug up on the farm.</summary>
    static bool LaidThere(GameLocation location, SObject o)
        => o.IsSpawnedObject && (location is AnimalHouse && !o.bigCraftable.Value || o.QualifiedItemId == "(O)430");

    /// <summary>What an auto-grabber is holding.</summary>
    static Chest Grabbed(SObject o) => o.QualifiedItemId == "(BC)165" && o.heldObject.Value is Chest held && !held.isEmpty() ? held : null;

    /// <summary>An empty feeding spot, while there's hay in a silo and not yet enough out for everyone.</summary>
    static Vector2? Hungry(AnimalHouse house)
    {
        if (Game1.getFarm().piecesOfHay.Value <= 0) return null;
        var layer = house.map.Layers[0];
        int out_ = 0;
        Vector2? empty = null;
        for (int x = 0; x < layer.LayerWidth; x++)
            for (int y = 0; y < layer.LayerHeight; y++)
            {
                if (house.doesTileHaveProperty(x, y, "Trough", "Back") == null) continue;
                var at = new Vector2(x, y);
                if (house.objects.TryGetValue(at, out var o)) { if (o.QualifiedItemId == "(O)178") out_++; }
                else empty ??= at;
            }
        return out_ < house.animalsThatLiveHere.Count ? empty : null;
    }

    /// <summary>The barns a butler looks after from here: all of them from the farm, or the one it's inside.</summary>
    static IEnumerable<Building> Barns(GameLocation location)
    {
        IEnumerable<Building> all = location is AnimalHouse ? new[] { location.ParentBuilding } : location.IsFarm ? location.buildings : Enumerable.Empty<Building>();
        return all.Where(b => b?.GetIndoors() is AnimalHouse && b.animalDoor.X >= 0);
    }

    /// <summary>Open on a fine morning; shut in the evening, but only once everyone is back inside.</summary>
    static bool DoorWrong(Building b)
    {
        var farm = Game1.getFarm();
        bool fine = !farm.IsRainingHere() && !farm.IsWinterHere();
        if (!b.animalDoorOpen.Value) return fine && Game1.timeOfDay >= 630 && Game1.timeOfDay < 1700;
        var house = (AnimalHouse)b.GetIndoors();
        return Game1.timeOfDay >= 1800 && house.animalsThatLiveHere.All(id => house.animals.ContainsKey(id));
    }

    /// <summary>Post a butler inside a building, with the jobs that make sense there.</summary>
    public string SendInto(Butler butler, Building building)
    {
        var inside = building.GetIndoors();
        if (inside == null) return "That one has no inside to work in.";
        Drop(butler);
        var door = inside.warps.FirstOrDefault();
        var entry = door == null ? new Vector2(3, 3) : new Vector2(door.X, door.Y - 1);
        butler.Stays = true;
        butler.Where = inside.NameOrUniqueName;
        butler.X = (int)entry.X;
        butler.Y = (int)entry.Y;
        butler.Reach = Reaches.Length - 1;
        if (inside is AnimalHouse)
            foreach (var job in new[] { "Drops", "Produce", "Feed", "Pet", "Machines" })
                butler.Jobs.Add(job);
        else
            foreach (var job in new[] { "Drops", "Machines" })
                butler.Jobs.Add(job);
        butler.Body.Where = null;
        _failed.Clear();
        Save();
        return null;
    }

    /// <summary>Buildings a butler can work inside.</summary>
    public static List<Building> Workplaces()
        => Game1.getFarm().buildings.Where(b => !b.isCabin && b.GetIndoors() != null).ToList();

    // ---------------------------------------------------------------- doing it

    bool Do(Butler butler, GameLocation location, Task task)
    {
        var tile = task.Tile;
        switch (task.Job)
        {
            case "Drops":
                var debris = (Debris)task.Thing;
                var loose = debris.item ?? (debris.itemId.Value is { } looseId ? ItemRegistry.Create(looseId, allowNull: true) : null);
                if (!CanStore(butler, location, loose)) return false;
                foreach (var got in Receive(() =>
                {
                    while (debris.Chunks.Count > 0 && debris.collect(Me, debris.Chunks[0])) debris.Chunks.RemoveAt(0);
                }))
                    Store(butler, location, tile, got);
                if (debris.Chunks.Count > 0) return false;
                location.debris.Remove(debris);
                location.localSound("coin");
                return true;

            case "Water":
                if (DirtAt(location, tile) is not { } wet || !Dry(wet)) return false;
                wet.state.Value = HoeDirt.watered;
                location.localSound("slosh");
                return true;

            case "Harvest":
                if (DirtAt(location, tile) is not { } ripe || !Ripe(ripe)) return false;
                var crop = ripe.crop.forageCrop.Value ? "(O)399" : ripe.crop.indexOfHarvest.Value;
                if (!CanStore(butler, location, ItemRegistry.Create(crop, allowNull: true))) return false;
                int given = 0;
                var hands = new Hands(item => { given++; Store(butler, location, tile, item); }) { currentLocation = location, Position = tile * 64f };
                bool finished = ripe.crop.harvest((int)tile.X, (int)tile.Y, ripe, hands);
                if (finished) ripe.destroyCrop(false);
                return finished || given > 0;

            case "Plant":
                var soil = DirtAt(location, tile);
                var (seed, from) = Seed(butler, location, soil);
                if (seed == null) return false;
                soil.crop = new Crop(seed.ItemId, (int)tile.X, (int)tile.Y, location);
                if (location.IsRainingHere() && location.IsOutdoors) soil.state.Value = HoeDirt.watered;
                soil.applySpeedIncreases(Me);
                if (seed.Stack > 1) seed.Stack--;
                else from[from.IndexOf(seed)] = null;
                location.localSound("dirtyHit");
                return true;

            case "Machines":
                if (!location.objects.TryGetValue(tile, out var machine) || !Full(machine)) return false;
                if (!CanStore(butler, location, machine.heldObject.Value)) return false;
                bool emptied = false;
                foreach (var got in Receive(() => emptied = machine.checkForAction(Me)))
                    Store(butler, location, tile, got);
                return emptied;

            case "Forage":
                if (!location.objects.TryGetValue(tile, out var wild) || !Forage(wild)) return false;
                var found = (SObject)wild.getOne();
                found.Quality = Me.professions.Contains(16) ? 4 : wild.Quality;
                if (!CanStore(butler, location, found)) return false;
                location.objects.Remove(tile);
                Store(butler, location, tile, found);
                Me.gainExperience(2, 7);
                location.localSound("pickUpItem");
                return true;

            case "Clear":
                if (!location.objects.TryGetValue(tile, out var junk) || !Rubbish(junk)) return false;
                if (junk.IsWeeds()) junk.cutWeed(Me);
                else if (junk.IsTwig()) Game1.createObjectDebris("(O)388", (int)tile.X, (int)tile.Y, -1, 0, 1f, location);
                else location.OnStoneDestroyed(junk.ItemId, (int)tile.X, (int)tile.Y, Me);
                location.objects.Remove(tile);
                return true;

            case "Pet":
                ((FarmAnimal)task.Thing).pet(Me, true);
                return true;

            case "Produce":
                if (task.Thing is FarmAnimal animal)
                {
                    if (!Milkable(animal)) return false;
                    var produce = ItemRegistry.Create<SObject>("(O)" + animal.currentProduce.Value);
                    produce.Quality = animal.produceQuality.Value;
                    if (animal.hasEatenAnimalCracker.Value) produce.Stack = 2;
                    if (!CanStore(butler, location, produce)) return false;
                    animal.HandleStatsOnProduceCollected(produce, (uint)produce.Stack);
                    animal.currentProduce.Value = null;
                    animal.friendshipTowardFarmer.Value = Math.Min(1000, animal.friendshipTowardFarmer.Value + 5);
                    animal.ReloadTextureIfNeeded();
                    Me.gainExperience(0, 5);
                    Store(butler, location, tile, produce);
                    return true;
                }
                if (!location.objects.TryGetValue(tile, out var laid)) return false;
                if (Grabbed(laid) is { } grabber)
                {
                    foreach (var item in grabber.Items.Where(i => i != null).ToList())
                    {
                        if (!CanStore(butler, location, item)) return false;
                        grabber.Items.Remove(item);
                        Store(butler, location, tile, item);
                    }
                    grabber.clearNulls();
                    return true;
                }
                var egg = (SObject)laid.getOne();
                egg.Quality = laid.Quality;
                if (!CanStore(butler, location, egg)) return false;
                location.objects.Remove(tile);
                Store(butler, location, tile, egg);
                Me.gainExperience(0, 5);
                location.localSound("pickUpItem");
                return true;

            case "Feed":
                var hay = GameLocation.GetHayFromAnySilo(location.GetRootLocation());
                if (hay == null || location.objects.ContainsKey(tile)) return false;
                location.objects.Add(tile, hay);
                location.localSound("woodyStep");
                return true;

            case "Doors":
                var barn = (Building)task.Thing;
                if (!DoorWrong(barn)) return false;
                barn.animalDoorOpen.Value = !barn.animalDoorOpen.Value;
                location.localSound("doorCreak");
                return true;
        }
        return false;
    }

    // ---------------------------------------------------------------- drawing

    public void Draw(SpriteBatch b)
    {
        if (Game1.eventUp) return;
        var here = Game1.currentLocation.NameOrUniqueName;
        for (int i = 0; i < All.Count; i++)
        {
            var butler = All[i];
            if (butler.Body.Where != here || KindOf(butler.Look, butler.Colour) is not { } kind) continue;
            float bob = (float)Math.Sin(Game1.currentGameTime.TotalGameTime.TotalMilliseconds / 250 + i * 1.7) * 4f;
            // only the Junimos float, and not while asleep
            if (!kind.Id.Contains("Junimo") || butler.Break == Pastime.Nap) bob = 0f;
            float layer = Math.Max(0f, butler.Body.Feet.Y / 10000f);
            // farm animals have a picture of themselves asleep
            int? frame = butler.Break == Pastime.Nap && kind.Id.StartsWith("Farm:")
                && Game1.farmAnimalData.TryGetValue(kind.Id["Farm:".Length..], out var data) ? data.SleepFrame : null;
            Critters.Draw(b, kind, butler.Body.Feet + new Vector2(0f, bob), butler.Body.Facing, butler.Body.Moving, 1f, layer, frame);

            int bubble = butler.Break switch { Pastime.Nap => 24, Pastime.Music => 56, Pastime.Visit when !butler.Body.Moving => 20, _ => 0 };
            if (bubble == 0) continue;
            int emote = bubble + (int)(Game1.currentGameTime.TotalGameTime.TotalMilliseconds / 250) % 4;
            var above = Game1.GlobalToLocal(Game1.viewport, butler.Body.Feet - new Vector2(32f, Critters.TallOf(kind) * 4f + 68f));
            b.Draw(Game1.emoteSpriteSheet, above, new Rectangle(emote * 16 % Game1.emoteSpriteSheet.Width, emote * 16 / Game1.emoteSpriteSheet.Width * 16, 16, 16),
                Color.White, 0f, Vector2.Zero, 4f, SpriteEffects.None, 0.9f);
        }
    }

    public void Reset()
    {
        _all = null;
        _claimed.Clear();
        _failed.Clear();
        StopChoosing();
        _villagers.Clear();
        _warned = -3600;
    }
}
