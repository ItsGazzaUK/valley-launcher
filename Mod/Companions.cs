using HarmonyLib;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using StardewValley;
using StardewValley.Characters;

namespace ValleyFinder;

/// <summary>The mount and the second pet.</summary>
public class Companions
{
    const string PetKey = "GazzaUK.ValleyFinder/Pet", MountKey = "GazzaUK.ValleyFinder/Mount",
        SummonedKey = "GazzaUK.ValleyFinder/Summoned";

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
    }

    // ---------------------------------------------------------------- drawing

    public void Draw(SpriteBatch b)
    {
        if (Game1.eventUp) return;
        if (Critters.Find(PetKind) is { } pet && Pet.Where == Game1.currentLocation.NameOrUniqueName)
            Critters.Draw(b, pet, Pet.Feet, Pet.Facing, Pet.Moving, Looks.Size("Pet"), Math.Max(0f, Pet.Feet.Y / 10000f));
    }

    public void Reset()
    {
        Pet.Where = null;
        _toMount = null;
        _summoned.Clear();
        Critters.Reset();
    }
}
