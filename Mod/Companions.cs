using HarmonyLib;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using StardewValley;
using StardewValley.Characters;
using StardewValley.Objects;
using StardewValley.TerrainFeatures;

namespace ValleyFinder;

/// <summary>The mount, the second pet and the Junimo Butler.</summary>
public class Companions
{
    const string PetKey = "GazzaUK.ValleyFinder/Pet", MountKey = "GazzaUK.ValleyFinder/Mount",
        ButlerKey = "GazzaUK.ValleyFinder/Butler", SummonedKey = "GazzaUK.ValleyFinder/Summoned";

    /// <summary>Something that walks after the farmer. It is only ever drawn, never added to the world.</summary>
    public class Follower
    {
        public Vector2 Feet;
        public int Facing = 2;
        public bool Moving;
        public string Where;

        public void StepTo(Vector2 target, float speed, float stopAt)
        {
            var gap = target - Feet;
            float distance = gap.Length();
            // the margin matters: creeping up to exactly stopAt would never count as arriving
            Moving = distance > stopAt + 1f;
            if (!Moving) return;
            Feet += gap / distance * Math.Min(speed, distance - stopAt);
            Facing = Math.Abs(gap.X) > Math.Abs(gap.Y) ? (gap.X > 0 ? 1 : 3) : (gap.Y > 0 ? 2 : 0);
        }

        /// <summary>Appear beside the farmer after a door or a long way away.</summary>
        public bool CatchUp(Vector2 side)
        {
            var me = Game1.player.getStandingPosition();
            if (Where == Game1.currentLocation.NameOrUniqueName && Vector2.Distance(Feet, me) < 900f) return false;
            Where = Game1.currentLocation.NameOrUniqueName;
            Feet = me + side;
            return true;
        }
    }

    public Follower Pet { get; } = new();
    public Follower Butler { get; } = new();
    public int Collected { get; private set; }
    public int Watered { get; private set; }

    Debris _drop;
    Vector2? _crop;
    int _rest, _busy;
    readonly HashSet<Debris> _cannotTake = new();
    readonly List<(Horse Horse, int Born)> _summoned = new();
    Horse _toMount;

    static Farmer Me => Game1.player;

    public Companions(string modId, Action<string> warn)
    {
        try
        {
            new Harmony(modId).Patch(AccessTools.Method(typeof(Horse), nameof(Horse.draw), new[] { typeof(SpriteBatch) }),
                prefix: new HarmonyMethod(typeof(Companions), nameof(DrawAsAnimal)));
        }
        catch (Exception ex) { warn("Ride anything couldn't change how the horse looks: " + ex.Message); }
    }

    // ---------------------------------------------------------------- choices, kept in the save

    static string Read(Farmer who, string key) => who.modData.TryGetValue(key, out var value) ? value : "";

    static void Write(string key, string value)
    {
        if (string.IsNullOrEmpty(value)) Me.modData.Remove(key);
        else Me.modData[key] = value;
    }

    public string PetKind { get => Read(Me, PetKey); set { Write(PetKey, value); Pet.Where = null; } }
    public string MountKind { get => Read(Me, MountKey); set => Write(MountKey, value); }
    public bool ButlerOn { get => Read(Me, ButlerKey) == "1"; set { Write(ButlerKey, value ? "1" : ""); Butler.Where = null; } }

    // ---------------------------------------------------------------- riding

    /// <summary>Ride something even without a stable. Returns why not, or null.</summary>
    public string HopOn()
    {
        if (Me.isRidingHorse()) return null;
        var location = Game1.currentLocation;
        if (!location.IsOutdoors) return "Go outside first.";
        if (Game1.eventUp || Game1.isFestival()) return "Not during this.";
        var horse = new Horse(Guid.NewGuid(), Me.TilePoint.X, Me.TilePoint.Y);
        horse.modData[SummonedKey] = "1";
        horse.Name = "Mount";
        horse.Position = Me.Position;
        location.characters.Add(horse);
        _summoned.Add((horse, Game1.ticks));
        _toMount = horse;
        return null;
    }

    public void HopOff()
    {
        if (Me.mount != null) Me.mount.checkAction(Me, Game1.currentLocation);
    }

    /// <summary>A summoned mount belongs to nobody, so it must not be around when the game saves.</summary>
    public void SendMountsAway()
    {
        _toMount = null;
        if (Me.mount != null && Me.mount.modData.ContainsKey(SummonedKey)) Me.mount.dismount();
        foreach (var (horse, _) in _summoned) horse.currentLocation?.characters.Remove(horse);
        _summoned.Clear();
    }

    void UpdateMounts()
    {
        // the menu has to be shut before the game will let the farmer climb on
        if (_toMount != null && Game1.activeClickableMenu == null && Me.CanMove)
        {
            _toMount.checkAction(Me, Game1.currentLocation);
            _toMount = null;
        }
        // once climbed off (or never climbed on) it goes
        for (int i = _summoned.Count - 1; i >= 0; i--)
        {
            var (horse, born) = _summoned[i];
            if (horse == _toMount || Me.mount == horse || horse.rider != null || Game1.ticks - born < 120) continue;
            horse.currentLocation?.characters.Remove(horse);
            _summoned.RemoveAt(i);
        }
    }

    static bool DrawAsAnimal(Horse __instance, SpriteBatch b)
    {
        var rider = __instance.rider;
        var kind = Critters.Find(Read(rider ?? Game1.player, MountKey));
        if (kind == null) return true;
        var box = __instance.GetBoundingBox();
        float size = (kind.Width <= 16 ? 2f : 1f) * Looks.Size("Mount");
        // behind the rider, so the farmer sits on top
        float layer = Math.Max(0f, (__instance.Position.Y + 20f) / 10000f);
        Critters.Draw(b, kind, new Vector2(box.Center.X, box.Bottom), __instance.FacingDirection,
            rider != null && rider.isMoving(), size, layer);
        return false;
    }

    // ---------------------------------------------------------------- every tick

    public void Update()
    {
        UpdateMounts();
        if (Game1.eventUp || Game1.activeClickableMenu != null) return;
        if (PetKind != "")
        {
            Pet.CatchUp(new Vector2(-72f, 8f));
            Pet.StepTo(Me.getStandingPosition(), Math.Max(4f, Vector2.Distance(Pet.Feet, Me.getStandingPosition()) / 24f), 96f);
        }
        if (ButlerOn) Work();
    }

    // ---------------------------------------------------------------- the butler

    void Work()
    {
        var location = Game1.currentLocation;
        if (Butler.CatchUp(new Vector2(72f, 8f)))
        {
            _drop = null;
            _crop = null;
            _cannotTake.Clear();
        }
        if (_rest > 0) _rest--;
        if (_drop != null && (!location.debris.Contains(_drop) || _drop.Chunks.Count == 0)) _drop = null;
        if (_drop == null && _crop == null && _rest == 0 && Game1.ticks % 10 == 0) LookForJobs(location);

        // never stuck on one job: give up after a few seconds
        _busy = _drop == null && _crop == null ? 0 : _busy + 1;
        if (_busy > 600)
        {
            if (_drop != null) _cannotTake.Add(_drop);
            _drop = null;
            _crop = null;
        }

        if (_drop != null)
        {
            var target = _drop.Chunks[0].position.Value + new Vector2(32f, 32f);
            Butler.StepTo(target, 8f, 32f);
            if (!Butler.Moving) PickUp(location);
        }
        else if (_crop is { } tile)
        {
            Butler.StepTo(tile * 64f + new Vector2(32f, 48f), 8f, 12f);
            if (Butler.Moving) return;
            if (DirtAt(location, tile) is { } dirt && dirt.needsWatering())
            {
                dirt.state.Value = HoeDirt.watered;
                Watered++;
                _rest = 12;
                location.localSound("slosh");
            }
            _crop = null;
        }
        else Butler.StepTo(Me.getStandingPosition(), Math.Max(5f, Vector2.Distance(Butler.Feet, Me.getStandingPosition()) / 20f), 128f);
    }

    static HoeDirt DirtAt(GameLocation location, Vector2 tile)
    {
        if (location.terrainFeatures.TryGetValue(tile, out var feature) && feature is HoeDirt dirt) return dirt;
        return location.objects.TryGetValue(tile, out var o) && o is IndoorPot pot ? pot.hoeDirt.Value : null;
    }

    /// <summary>Things lying about that it may take: not what was thrown out on purpose.</summary>
    bool Wanted(Debris d)
        => (d.item != null || d.itemId.Value != null) && d.Chunks.Count > 0 && !_cannotTake.Contains(d)
           && d.debrisType.Value is not (Debris.DebrisType.CHUNKS or Debris.DebrisType.ARCHAEOLOGY)
           && d.DroppedByPlayerID.Value != Me.UniqueMultiplayerID;

    void LookForJobs(GameLocation location)
    {
        var me = Me.getStandingPosition();
        _drop = location.debris.Where(Wanted)
            .Select(d => (Debris: d, Distance: Vector2.Distance(d.Chunks[0].position.Value, me)))
            .Where(d => d.Distance < 640f)
            .OrderBy(d => d.Distance).Select(d => d.Debris).FirstOrDefault();
        if (_drop != null) return;

        var tile = Me.Tile;
        float best = float.MaxValue;
        for (int x = -6; x <= 6; x++)
            for (int y = -6; y <= 6; y++)
            {
                var at = tile + new Vector2(x, y);
                if (DirtAt(location, at) is not { crop: not null } dirt || !dirt.needsWatering() || dirt.state.Value != HoeDirt.dry) continue;
                float distance = Vector2.Distance(at * 64f, Butler.Feet);
                if (distance < best) { best = distance; _crop = at; }
            }
    }

    void PickUp(GameLocation location)
    {
        var debris = _drop;
        _drop = null;
        while (debris.Chunks.Count > 0)
        {
            if (!debris.collect(Me, debris.Chunks[0])) { _cannotTake.Add(debris); return; }
            debris.Chunks.RemoveAt(0);
            Collected++;
        }
        location.debris.Remove(debris);
        location.localSound("coin");
        _rest = 4;
    }

    // ---------------------------------------------------------------- drawing

    public void Draw(SpriteBatch b)
    {
        if (Game1.eventUp) return;
        if (Critters.Find(PetKind) is { } pet && Pet.Where == Game1.currentLocation.NameOrUniqueName)
            Critters.Draw(b, pet, Pet.Feet, Pet.Facing, Pet.Moving, Looks.Size("Pet"), Math.Max(0f, Pet.Feet.Y / 10000f));
        if (ButlerOn && Butler.Where == Game1.currentLocation.NameOrUniqueName && Critters.Find("Junimo") is { } junimo)
        {
            float bob = (float)Math.Sin(Game1.currentGameTime.TotalGameTime.TotalMilliseconds / 250) * 4f;
            Critters.Draw(b, junimo with { Tint = new Color(90, 200, 255) }, Butler.Feet + new Vector2(0f, bob), Butler.Facing, Butler.Moving, 1f,
                Math.Max(0f, Butler.Feet.Y / 10000f));
        }
    }

    public void Reset()
    {
        Pet.Where = Butler.Where = null;
        _drop = null;
        _crop = null;
        _toMount = null;
        _summoned.Clear();
        _cannotTake.Clear();
        Collected = Watered = 0;
        Critters.Reset();
    }
}
