using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using StardewValley;

namespace ValleyFinder;

/// <summary>Everything the quick wheel can do.</summary>
public partial class ModEntry
{
    public List<Shortcut> Shortcuts()
    {
        static void Note(string text) => Game1.addHUDMessage(new HUDMessage(text) { noIcon = true });
        static void Try(string problem) { if (problem != null) Game1.showRedMessage(problem); }
        void Page(MagicPage page) => Game1.activeClickableMenu = FinderMenu.OnMagic(this, page);
        void Boost(Action flip)
        {
            // the boost switches only act while boosts are on
            Config.BoostsEnabled = true;
            flip();
        }
        void Time(int time)
        {
            if (ValleyFinder.Customise.SetTime(time) is { } problem) Game1.showRedMessage(problem);
            else Note($"It's now {Game1.getTimeOfDayString(Game1.timeOfDay)}.");
        }

        return new List<Shortcut>
        {
            new("place", "Place anywhere", "(BC)130", () => { Builder.Off(); Painter.Off(); Placing.Toggle(); }, () => Placing.Active),
            new("ride", "Hop on / off", "critter:Farm:White Cow", () => { if (Game1.player.isRidingHorse()) Companions.HopOff(); else Try(Companions.HopOn()); }, () => Game1.player.isRidingHorse()),
            new("sit", "Sit down", "(F)0", () => Try(Antics.SitToggle()), () => Antics.Sitting),
            new("home", "Take me home", "(O)688", () => Boosts.GoHome()),
            new("water", "Water my crops", "(T)WateringCan", () => Note($"Watered {Boosts.WaterCrops()} crops.")),
            new("butlers", "Butlers", "critter:Junimo", () => Page(MagicPage.Butlers)),
            new("fish", "Fish anywhere", "(O)128", () => { Antics.FishAnywhere = !Antics.FishAnywhere; Note("Fish anywhere " + (Antics.FishAnywhere ? "on." : "off.")); }, () => Antics.FishAnywhere),
            new("menu", "Open the finder", "(O)102", () => Game1.activeClickableMenu = new FinderMenu(this)),
            new("paint", "Map painter", "(O)328", () => { Builder.Off(); Placing.Off(); Painter.Toggle(); }, () => Painter.Active),
            new("throw", "Throw it", "(O)276", () =>
            {
                var me = Game1.player;
                var aim = new Vector2(me.FacingDirection == 1 ? 1 : me.FacingDirection == 3 ? -1 : 0, me.FacingDirection == 2 ? 1 : me.FacingDirection == 0 ? -1 : 0);
                Try(Antics.Throw(me.getStandingPosition() + aim * 4 * 64f));
            }),
            new("plant", "Plant it", "(O)472", () => Try(Plants.Sow(Game1.player.GetGrabTile()))),
            new("come", "Butlers, come here", "(O)458", () =>
            {
                foreach (var butler in Butlers.All) Butlers.Follow(butler);
                Note(Butlers.All.Count == 0 ? "You haven't got any butlers yet." : "Your butlers are coming.");
            }),
            new("pets", "Pet all animals", "(O)176", () => Note($"Petted {Boosts.PetAnimals()} animals.")),
            new("refill", "Refill me", "(O)773", () => { Boosts.Refill(); Note("Energy and health topped up."); }),
            new("speed", "Fast feet", "(O)395", () => Boost(() => Config.FastFeet = !Config.FastFeet), () => Config.BoostsEnabled && Config.FastFeet),
            new("magnet", "Big magnet", "(O)787", () => Boost(() => Config.BigMagnet = !Config.BigMagnet), () => Config.BoostsEnabled && Config.BigMagnet),
            new("morning", "Make it 6am", "(O)421", () => Time(600)),
            new("evening", "Make it 6pm", "(O)769", () => Time(1800)),
            new("later", "1 hour on", "(O)768", () => Time(ValleyFinder.Customise.Shift(Game1.timeOfDay, 60))),
            new("clock", "Stop the clock", "(O)797", () => Config.StopClock = !Config.StopClock, () => Config.StopClock),
            new("hud", "Hide the HUD", "(O)80", () => Config.HideHud = !Config.HideHud, () => Config.HideHud),
            new("myself", "Be myself again", "(H)0", () =>
            {
                Looks.Form = "";
                Looks.Worn = "";
                Looks.SetSize("Me", 2);
            }),
            new("spawner", "Item spawner", "(O)74", () => Game1.activeClickableMenu = FinderMenu.OnSpawner(this)),
            new("make", "Item maker", "(O)72", () => Page(MagicPage.Items)),
            new("be", "Be and wear", "critter:Farm:White Chicken", () => Page(MagicPage.Be)),
            new("people", "Villagers", "(O)221", () => Page(MagicPage.People)),
            new("build", "Build", "(O)709", () => Page(MagicPage.Build)),
            new("cook", "Cook", "(O)194", () => Page(MagicPage.Cook))
        };
    }

    public void DrawShortcutIcon(SpriteBatch b, Shortcut shortcut, Rectangle box)
    {
        if (shortcut.Icon.StartsWith("critter:"))
        {
            if (Critters.Find(shortcut.Icon["critter:".Length..]) is { } kind) Critters.DrawIcon(b, kind, box);
        }
        else ValleyFinder.Draw.Item(b, shortcut.Icon, box);
    }
}
