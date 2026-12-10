#if SELFTEST
// Developer-only: the time changer (VALLEYFINDER_TIME=1 runs only this).
using Microsoft.Xna.Framework;
using StardewValley;

namespace ValleyFinder;

public partial class ModEntry
{
    List<Action> TimeSteps()
    {
        var steps = new List<Action>();
        void Expect(string name, bool ok, string extra = "") => Log($"{(ok ? "ok  " : "FAIL")} {name} {extra}");
        void Wait(int n) { for (int i = 0; i < n; i++) steps.Add(() => { }); }
        int Brightness() => Game1.outdoorLight.R + Game1.outdoorLight.G + Game1.outdoorLight.B;
        void Shot(string name)
        {
            using var world = File.Create(Path.Combine(_out, name + ".png"));
            Game1.game1.screen.SaveAsPng(world, Game1.game1.screen.Width, Game1.game1.screen.Height);
        }

        steps.Add(() => Game1.warpFarmer("Town", 29, 67, 2));
        Wait(3);
        var keg = new Vector2(27, 69);
        steps.Add(() =>
        {
            Expect("arithmetic", Customise.Shift(950, 10) == 1000 && Customise.Shift(1000, -10) == 950
                && Customise.Shift(600, -60) == 600 && Customise.Shift(2550, 60) == 2550 && Customise.Shift(2350, 10) == 2400);
            var machine = ItemRegistry.Create<StardewValley.Object>("(BC)12");
            machine.TileLocation = keg;
            machine.heldObject.Value = ItemRegistry.Create<StardewValley.Object>("(O)348");
            machine.MinutesUntilReady = 600;
            Game1.currentLocation.objects[keg] = machine;
            Expect("morning", Customise.SetTime(800) == null && Game1.timeOfDay == 800, Game1.timeOfDay.ToString());
        });
        Wait(1);
        int day = 0, left = 0;
        steps.Add(() => { day = Brightness(); left = Game1.currentLocation.objects[keg].MinutesUntilReady; Shot("time-morning"); });
        steps.Add(() => Expect("forward to 10pm", Customise.SetTime(2200) == null && Game1.timeOfDay == 2200, Game1.timeOfDay.ToString()));
        Wait(1);
        steps.Add(() =>
        {
            Expect("it goes dark", Brightness() != day, $"{day} -> {Brightness()}");
            Expect("machines keep up", Game1.currentLocation.objects[keg].MinutesUntilReady < left, $"{left} -> {Game1.currentLocation.objects[keg].MinutesUntilReady}");
            Shot("time-night");
        });
        steps.Add(() => Expect("back to 9am", Customise.SetTime(900) == null && Game1.timeOfDay == 900, Game1.timeOfDay.ToString()));
        Wait(1);
        steps.Add(() => { Expect("daylight returns", Brightness() == day, $"{Brightness()} was {day}"); Shot("time-back"); });
        steps.Add(() => { Customise.SetTime(100); Expect("never before 6am", Game1.timeOfDay == 600, Game1.timeOfDay.ToString()); });
        steps.Add(() => { Customise.SetTime(2600); Expect("never as far as passing out", Game1.timeOfDay == 2550, Game1.timeOfDay.ToString()); });
        steps.Add(() => { Customise.SetTime(1200); Config.StopClock = true; Game1.options.pauseWhenOutOfFocus = false; });
        Wait(20);
        steps.Add(() => { Expect("stopped clock stays put", Game1.timeOfDay == 1200 && Game1.gameTimeInterval < 40, $"{Game1.timeOfDay} {Game1.gameTimeInterval}"); Config.StopClock = false; });
        Wait(1);
        steps.Add(() => Expect("and runs again", Game1.gameTimeInterval > 200 || Game1.timeOfDay > 1200, $"{Game1.timeOfDay} {Game1.gameTimeInterval}"));
        steps.Add(() =>
        {
            var menu = new FinderMenu(this, Tab.Colours);
            typeof(FinderMenu).GetField("_customPage", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic).SetValue(null, CustomPage.World);
            Render("time-menu", menu);
            Game1.keyboardDispatcher.Subscriber = null;
        });
        return steps;
    }
}
#endif
