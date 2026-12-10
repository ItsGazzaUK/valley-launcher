using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using StardewValley;
using StardewValley.Tools;

namespace ValleyFinder;

/// <summary>Throw anything, sit anywhere and fish anywhere.</summary>
public class Antics
{
    static Farmer Me => Game1.player;

    // ---------------------------------------------------------------- throwing

    class Flight
    {
        public Item Item;
        public GameLocation Where;
        public Vector2 From, To;
        public int Tick;
    }

    // the first long arc, then two smaller bounces
    static readonly (int Ticks, float Height)[] Hops = { (32, 160f), (16, 48f), (10, 18f) };
    static int Total => Hops.Sum(h => h.Ticks);

    readonly List<Flight> _flying = new();

    public int InTheAir => _flying.Count;

    /// <summary>Fling one of what's in hand at a spot. Returns why not, or null.</summary>
    public string Throw(Vector2 target)
    {
        var item = Me.CurrentItem;
        if (item == null || item is Tool) return "Hold something to throw (tools stay with you).";
        if (Game1.eventUp) return "Not during this.";
        var one = item.Stack > 1 ? item.getOne() : item;
        if (item.Stack > 1) item.Stack--;
        else Me.removeItemFromInventory(item);
        one.Stack = 1;
        var from = Me.getStandingPosition();
        var gap = target - from;
        // as far as an arm can manage
        if (gap.Length() > 8 * 64f) target = from + Vector2.Normalize(gap) * 8 * 64f;
        _flying.Add(new Flight { Item = one, Where = Game1.currentLocation, From = from, To = target });
        Game1.playSound("throwDownITem");
        return null;
    }

    static Vector2 Along(Flight flight, out float height)
    {
        int t = flight.Tick;
        float travelled = 0f;
        var shares = new[] { 0.7f, 0.2f, 0.1f };
        for (int i = 0; i < Hops.Length; i++)
        {
            if (t <= Hops[i].Ticks)
            {
                float part = t / (float)Hops[i].Ticks;
                height = Hops[i].Height * 4f * part * (1f - part);
                return Vector2.Lerp(flight.From, flight.To, travelled + shares[i] * part);
            }
            t -= Hops[i].Ticks;
            travelled += shares[i];
        }
        height = 0f;
        return flight.To;
    }

    void Land(Flight flight)
    {
        var location = flight.Where;
        var tile = new Vector2((int)(flight.To.X / 64f), (int)(flight.To.Y / 64f));
        // water, lava, walls and off the map would swallow it, so it comes back instead
        if (!location.isTileOnMap(tile) || !location.isTilePassable(tile)
            || location.doesTileSinkDebris((int)tile.X, (int)tile.Y, Debris.DebrisType.OBJECT))
        {
            Return(flight);
            Game1.playSound("cancel");
            return;
        }
        var point = flight.To.ToPoint();
        var who = location.characters.FirstOrDefault(c => c.GetBoundingBox().Contains(point));
        who?.doEmote(16);
        location.animals.Values.FirstOrDefault(a => a.GetBoundingBox().Contains(point))?.doEmote(16);
        var debris = Game1.createItemDebris(flight.Item, flight.To - new Vector2(32f, 32f), -1, location, (int)flight.To.Y);
        // thrown on purpose: it stays where it lands, and the butler leaves it
        debris.DroppedByPlayerID.Value = Me.UniqueMultiplayerID;
        foreach (var chunk in debris.Chunks)
        {
            chunk.xVelocity.Value = 0f;
            chunk.yVelocity.Value = 0f;
        }
        location.localSound("thudStep");
    }

    static void Return(Flight flight)
    {
        if (Me.addItemToInventory(flight.Item) is { } over) Game1.createItemDebris(over, Me.getStandingPosition(), -1);
    }

    // ---------------------------------------------------------------- sitting

    public bool Sitting { get; private set; }
    int _facing;

    public string SitToggle()
    {
        if (Sitting)
        {
            Stand();
            return null;
        }
        if (Me.isRidingHorse() || Me.swimming.Value || Game1.eventUp || !Me.CanMove) return "Not right now.";
        Sitting = true;
        _facing = Me.FacingDirection;
        Pose();
        Game1.playSound("woodyStep");
        return null;
    }

    void Pose()
    {
        if (_facing == 2) Me.FarmerSprite.setCurrentSingleFrame(107, 32000, secondaryArm: true);
        else if (_facing == 0) Me.FarmerSprite.setCurrentSingleFrame(113, 32000);
        else Me.FarmerSprite.setCurrentSingleFrame(117, 32000, secondaryArm: false, flip: _facing == 3);
    }

    public void Stand()
    {
        if (!Sitting) return;
        Sitting = false;
        Me.completelyStopAnimatingOrDoingAction();
        Me.faceDirection(_facing);
    }

    // ---------------------------------------------------------------- fishing on dry land

    public bool FishAnywhere { get; set; }

    /// <summary>Where the float lies, and the ticks until a bite (negative: biting, counting down).</summary>
    public Vector2? Float { get; private set; }
    int _wait;
    GameLocation _fishingIn;

    static readonly (string Id, int Weight)[] Catches =
    {
        ("(O)129", 12), ("(O)131", 12), ("(O)145", 12), ("(O)142", 10), ("(O)132", 8), ("(O)137", 8), ("(O)128", 5), ("(O)148", 5), ("(O)149", 3),
        ("(O)163", 1), ("(O)168", 6), ("(O)169", 6), ("(O)170", 6), ("(O)171", 6), ("(O)221", 3), ("(O)72", 2), ("(O)797", 2), ("(O)74", 1),
        ("(H)0", 1), ("(O)166", 1), ("(O)126", 1), ("(O)107", 1)
    };

    /// <summary>A left click with a rod while fishing anywhere is on. Returns true when the game shouldn't see it.</summary>
    public bool FishClick(Vector2 tile)
    {
        if (!FishAnywhere || Me.CurrentItem is not FishingRod) return false;
        var location = Game1.currentLocation;
        if (Float != null)
        {
            if (_wait < 0) Reel();
            else Float = null;
            return true;
        }
        // real water is for real fishing
        if (!location.isTileOnMap(tile) || location.isWaterTile((int)tile.X, (int)tile.Y)) return false;
        Float = tile * 64f + new Vector2(32f, 32f);
        _fishingIn = location;
        _wait = Game1.random.Next(90, 240);
        Game1.playSound("cast");
        return true;
    }

    void Reel()
    {
        Float = null;
        int roll = Game1.random.Next(Catches.Sum(c => c.Weight));
        foreach (var (id, weight) in Catches)
        {
            if ((roll -= weight) >= 0) continue;
            var item = ItemRegistry.Create(id);
            if (Me.addItemToInventory(item) is { } over) Game1.createItemDebris(over, Me.getStandingPosition(), -1);
            Game1.addHUDMessage(HUDMessage.ForItemGained(item, 1));
            Game1.playSound("fishingRodBend");
            return;
        }
    }

    // ---------------------------------------------------------------- every tick and drawing

    public void Update()
    {
        for (int i = _flying.Count - 1; i >= 0; i--)
        {
            var flight = _flying[i];
            if (flight.Where != Game1.currentLocation)
            {
                _flying.RemoveAt(i);
                Return(flight);
            }
            else if (++flight.Tick >= Total)
            {
                _flying.RemoveAt(i);
                Land(flight);
            }
        }

        if (Sitting)
        {
            if (Me.movementDirections.Count > 0 || Me.UsingTool || Game1.eventUp) Stand();
            else
            {
                Pose();
                // a sit down does you good
                if (Game1.ticks % 60 == 0 && Game1.shouldTimePass() && Me.Stamina < Me.MaxStamina) Me.Stamina += 1;
            }
        }

        if (Float is { } spot && Game1.activeClickableMenu == null)
        {
            if (_fishingIn != Game1.currentLocation || Me.CurrentItem is not FishingRod || Vector2.Distance(spot, Me.getStandingPosition()) > 900f) Float = null;
            else if (--_wait == 0)
            {
                _wait = -1;
                Me.doEmote(16);
                Game1.playSound("fishBite");
            }
            else if (_wait < -75) Float = null;
        }
    }

    public void Draw(SpriteBatch b)
    {
        foreach (var flight in _flying)
        {
            if (flight.Where != Game1.currentLocation) continue;
            var ground = Along(flight, out float height);
            var data = ItemRegistry.GetDataOrErrorItem(flight.Item.QualifiedItemId);
            var source = data.GetSourceRect();
            var at = Game1.GlobalToLocal(Game1.viewport, ground);
            var shadow = Game1.shadowTexture.Bounds;
            b.Draw(Game1.shadowTexture, at, shadow, Color.White * 0.6f, 0f, new Vector2(shadow.Center.X, shadow.Center.Y), 3f, SpriteEffects.None, 0.9f);
            b.Draw(data.GetTexture(), at - new Vector2(0f, height + 24f), source, Color.White, flight.Tick * 0.25f,
                new Vector2(source.Width / 2f, source.Height / 2f), 3.5f, SpriteEffects.None, 0.95f);
        }
        if (Float is { } spot)
        {
            var from = Game1.GlobalToLocal(Game1.viewport, Me.getStandingPosition() - new Vector2(0f, 80f));
            var to = Game1.GlobalToLocal(Game1.viewport, spot + new Vector2(0f, _wait < 0 ? 6f : (float)Math.Sin(Game1.ticks / 12.0) * 3f));
            Utility.drawLineWithScreenCoordinates((int)from.X, (int)from.Y, (int)to.X, (int)to.Y, b, Color.White * 0.8f);
            b.Draw(Game1.staminaRect, new Rectangle((int)to.X - 6, (int)to.Y - 8, 12, 8), Color.Red);
            b.Draw(Game1.staminaRect, new Rectangle((int)to.X - 6, (int)to.Y, 12, 6), Color.White);
        }
    }

    /// <summary>Before saving or leaving: nothing may be left in the air.</summary>
    public void PutEverythingBack()
    {
        foreach (var flight in _flying) Return(flight);
        _flying.Clear();
        Stand();
        Float = null;
    }

    public void Reset()
    {
        _flying.Clear();
        Sitting = false;
        Float = null;
        FishAnywhere = false;
    }
}
