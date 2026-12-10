using Microsoft.Xna.Framework;
using StardewValley;

namespace ValleyFinder;

/// <summary>Summon anyone, hire anyone, and make villagers tiny or giant.</summary>
public class Villagers
{
    NPC _hired;
    bool _ignoredBefore;
    readonly HashSet<NPC> _resized = new();

    static Farmer Me => Game1.player;

    public NPC Hired => _hired;

    public static List<NPC> All()
        => Utility.getAllVillagers().Where(n => n.currentLocation != null && n.CanSocialize)
            .GroupBy(n => n.Name).Select(g => g.First()).OrderBy(n => n.displayName).ToList();

    static bool CanMeet(out string why)
    {
        why = Game1.eventUp || Game1.isFestival() ? "Not during this."
            : !PlaceAnywhere.AllowedHere(Game1.currentLocation) ? "They won't come into a place like this."
            : !Game1.IsMasterGame ? "Only the farm's owner can call villagers." : null;
        return why == null;
    }

    /// <summary>A clear square next to the farmer.</summary>
    static Vector2 Beside()
    {
        var location = Game1.currentLocation;
        foreach (var offset in new[] { new Vector2(1, 0), new Vector2(-1, 0), new Vector2(0, 1), new Vector2(0, -1), new Vector2(2, 0), new Vector2(-2, 0) })
            if (location.CanSpawnCharacterHere(Me.Tile + offset))
                return Me.Tile + offset;
        return Me.Tile;
    }

    static void Bring(NPC npc)
    {
        Game1.warpCharacter(npc, Game1.currentLocation, Beside());
        npc.controller = null;
        npc.temporaryController = null;
        npc.Halt();
        npc.faceGeneralDirection(Me.getStandingPosition(), 0, opposite: false);
    }

    /// <summary>Call someone over. Returns why not, or null.</summary>
    public string Summon(NPC npc)
    {
        if (!CanMeet(out var why)) return why;
        Bring(npc);
        npc.doEmote(16);
        Game1.playSound("wand");
        return null;
    }

    /// <summary>They follow the farmer until sent home, and keep chatting and taking gifts as normal.</summary>
    public string Hire(NPC npc)
    {
        if (!CanMeet(out var why)) return why;
        Dismiss();
        _hired = npc;
        _ignoredBefore = npc.ignoreScheduleToday;
        npc.ignoreScheduleToday = true;
        Bring(npc);
        npc.doEmote(20);
        Game1.playSound("achievement");
        return null;
    }

    /// <summary>Send the sidekick home. Also done before the day ends.</summary>
    public void Dismiss()
    {
        var npc = _hired;
        _hired = null;
        if (npc == null) return;
        npc.ignoreScheduleToday = _ignoredBefore;
        npc.controller = null;
        npc.Halt();
        if (Game1.getLocationFromName(npc.DefaultMap) is { } home)
            Game1.warpCharacter(npc, home, npc.DefaultPosition / 64f);
    }

    public void Update()
    {
        if (Game1.ticks % 15 == 0) ApplySize();
        if (_hired == null || Game1.eventUp || Game1.activeClickableMenu != null) return;
        var location = Game1.currentLocation;
        var gap = Me.Position - _hired.Position;
        if (_hired.currentLocation != location || gap.Length() > 900f)
        {
            // they wait outside the mines and festivals rather than follow in
            if (CanMeet(out _)) Bring(_hired);
            return;
        }
        // the game would otherwise walk them off somewhere
        _hired.controller = null;
        _hired.temporaryController = null;
        float distance = gap.Length();
        if (distance <= 112f)
        {
            _hired.Sprite.StopAnimation();
            return;
        }
        _hired.Position += gap / distance * Math.Min(Math.Max(4f, distance / 24f), distance - 112f);
        _hired.faceDirection(Math.Abs(gap.X) > Math.Abs(gap.Y) ? (gap.X > 0 ? 1 : 3) : (gap.Y > 0 ? 2 : 0));
        _hired.animateInFacingDirection(Game1.currentGameTime);
    }

    void ApplySize()
    {
        float size = Looks.Size("Villagers");
        if (size == 1f)
        {
            RestoreSizes();
            return;
        }
        foreach (var npc in Game1.currentLocation.characters)
            if (npc.IsVillager && npc.Scale != size)
            {
                npc.Scale = size;
                _resized.Add(npc);
            }
    }

    /// <summary>Also used before saving, so nobody stays giant without the mod.</summary>
    public void RestoreSizes()
    {
        foreach (var npc in _resized) npc.Scale = 1f;
        _resized.Clear();
    }

    public void Reset()
    {
        _hired = null;
        _resized.Clear();
    }
}
