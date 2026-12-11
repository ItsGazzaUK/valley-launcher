#if SELFTEST
// Developer-only: the quick wheel (VALLEYFINDER_WHEEL=1 runs only this).
using Microsoft.Xna.Framework;
using StardewValley;

namespace ValleyFinder;

public partial class ModEntry
{
    List<Action> WheelSteps()
    {
        var steps = new List<Action>();
        void Expect(string name, bool ok, string extra = "") => Log($"{(ok ? "ok  " : "FAIL")} {name} {extra}");
        void Wait(int n) { for (int i = 0; i < n; i++) steps.Add(() => { }); }
        var input = typeof(Game1).GetField("input", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public).GetValue(null);
        var press = input.GetType().GetMethod("OverrideButton");
        WheelMenu Wheel() => Game1.activeClickableMenu as WheelMenu;
        Point Centre(Rectangle r) => r.Center;
        List<string> kept = null;

        steps.Add(() => Game1.warpFarmer("Farm", 64, 20, 2));
        Wait(3);
        steps.Add(() =>
        {
            kept = Config.WheelSlots.ToList();
            Config.WheelSlots = new ModConfig().WheelSlots;
            var all = Shortcuts();
            Expect("every default exists", Config.WheelSlots.All(id => all.Any(s => s.Id == id)));
            Expect("ids are different", all.Select(s => s.Id).Distinct().Count() == all.Count, $"{all.Count} on offer");
        });
        // a real press of the key opens it; the press is gone by the next tick, which counts as letting go
        steps.Add(() => press.Invoke(input, new object[] { StardewModdingAPI.SButton.R, true }));
        steps.Add(() => Expect("R opens the wheel", Wheel() != null && Wheel().Chosen().Count == 8, Game1.activeClickableMenu?.GetType().Name ?? "no menu"));
        steps.Add(() => RenderGame("wheel", true));
        steps.Add(() =>
        {
            var wheel = Wheel();
            int count = wheel.Chosen().Count;
            bool right = Enumerable.Range(0, count).All(i => wheel.Pointed(Centre(wheel.CardAt(i, count)), count) == i);
            Expect("pointing at a card picks it", right);
            var middle = new Point(Game1.uiViewport.Width / 2, Game1.uiViewport.Height / 2 - 24);
            Expect("the middle picks nothing", wheel.Pointed(middle, count) == -1 && wheel.Pointed(new Point(5, 5), count) == -1);
            // sit is third
            var card = Centre(wheel.CardAt(2, count));
            wheel.Released(card);
            Expect("letting go on a card uses it", Game1.activeClickableMenu == null && Antics.Sitting);
            Antics.Stand();
        });
        Wait(1);
        steps.Add(() =>
        {
            Game1.activeClickableMenu = new WheelMenu(this, StardewModdingAPI.SButton.R);
        });
        steps.Add(() =>
        {
            var wheel = Wheel();
            Expect("a tap leaves it open or lets it be clicked", wheel != null || Game1.activeClickableMenu == null);
            wheel ??= new WheelMenu(this, StardewModdingAPI.SButton.R);
            Game1.activeClickableMenu = wheel;
            var box = wheel.CardAt(0, wheel.Chosen().Count);
            wheel.receiveLeftClick(box.Center.X, box.Center.Y);
            Expect("clicking a card uses it", Game1.activeClickableMenu == null && Placing.Active);
            Placing.Off();
        });
        // choosing what's on it
        steps.Add(() =>
        {
            var wheel = new WheelMenu(this, StardewModdingAPI.SButton.R);
            Game1.activeClickableMenu = wheel;
            wheel.Flip("paint");
            Expect("eight at most", Config.WheelSlots.Count == 8 && !Config.WheelSlots.Contains("paint"));
            wheel.Flip("sit");
            wheel.Flip("paint");
            Expect("swap one for another", Config.WheelSlots.Count == 8 && Config.WheelSlots[^1] == "paint" && !Config.WheelSlots.Contains("sit"));
            typeof(WheelMenu).GetField("_editing", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).SetValue(wheel, true);
            RenderGame("wheel-edit", true);
            Expect("remembered in the settings", Helper.ReadConfig<ModConfig>().WheelSlots.SequenceEqual(Config.WheelSlots));
            wheel.exitThisMenu(false);
        });
        // every one of them runs without an error
        foreach (var id in new[] { "place", "ride", "sit", "home", "water", "butlers", "fish", "menu", "paint", "throw", "plant", "come", "pets", "refill",
                     "speed", "magnet", "morning", "evening", "later", "clock", "hud", "myself", "spawner", "make", "be", "people", "build", "cook" })
        {
            steps.Add(() =>
            {
                Check("use " + id, () =>
                {
                    var shortcut = Shortcuts().First(s => s.Id == id);
                    shortcut.Use();
                    Log($"used {id}: menu={Game1.activeClickableMenu?.GetType().Name ?? "-"} on={shortcut.On?.Invoke()}");
                });
            });
            Wait(1);
            steps.Add(() =>
            {
                Game1.activeClickableMenu?.exitThisMenu(false);
                Game1.activeClickableMenu = null;
                if (id is "place") Placing.Off();
                if (id is "paint") Painter.Off();
                if (id is "ride") Companions.SendMountsAway();
                if (id is "sit") Antics.Stand();
                if (id is "fish") Antics.FishAnywhere = false;
                if (id is "speed") Config.FastFeet = false;
                if (id is "magnet") Config.BigMagnet = false;
                if (id is "clock") Config.StopClock = false;
                if (id is "hud") Config.HideHud = false;
            });
        }
        steps.Add(() =>
        {
            Config.WheelSlots = kept;
            Config.BoostsEnabled = false;
            SaveConfig();
        });
        return steps;
    }
}
#endif
