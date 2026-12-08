#if SELFTEST
// Developer-only: set VALLEYFINDER_PERF=1 to time what the mod costs per frame instead of the feature tests.
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using StardewValley;

namespace ValleyFinder;

public partial class ModEntry
{
    void Time(string name, int times, Action action, bool drawing = false)
    {
        var device = Game1.graphics.GraphicsDevice;
        using var target = new RenderTarget2D(device, Game1.uiViewport.Width, Game1.uiViewport.Height);
        var previous = device.GetRenderTargets();
        if (drawing)
        {
            device.SetRenderTarget(target);
            Game1.spriteBatch.Begin(SpriteSortMode.FrontToBack, BlendState.AlphaBlend, SamplerState.PointClamp);
        }
        action(); // once to warm up, not counted
        long bytes = GC.GetAllocatedBytesForCurrentThread();
        var watch = System.Diagnostics.Stopwatch.StartNew();
        for (int i = 0; i < times; i++) action();
        watch.Stop();
        bytes = GC.GetAllocatedBytesForCurrentThread() - bytes;
        if (drawing)
        {
            Game1.spriteBatch.End();
            device.SetRenderTargets(previous);
        }
        Log($"PERF {name,-34} {watch.Elapsed.TotalMilliseconds / times,9:0.000} ms  {bytes / times / 1024.0,9:0.0} KB");
    }

    List<Action> PerfSteps()
    {
        var steps = new List<Action>();
        steps.Add(() =>
        {
            _connectedThisSession = true;
            Config.BoostsEnabled = true;
            // what the game thread pays while a GIF and a still load in the background
            var watch = System.Diagnostics.Stopwatch.StartNew();
            double worst = 0;
            int ticks = 0;
            while ((Pictures.Get("owner.gif") == null | Pictures.Get("badge.png") == null) && ticks < 600)
            {
                var one = System.Diagnostics.Stopwatch.StartNew();
                Pictures.Pump();
                worst = Math.Max(worst, one.Elapsed.TotalMilliseconds);
                ticks++;
                System.Threading.Thread.Sleep(16);
            }
            Log($"PERF GIF load: worst game pause {worst:0.0} ms, ready after {watch.ElapsedMilliseconds} ms, frames={Pictures.Get("owner.gif")?.Frames.Length}");
            var me = Game1.player.getStandingPosition();
            var here = Game1.currentLocation.NameOrUniqueName;
            for (int i = 0; i < 5; i++)
                Pictures.Add(new Placed { File = i % 2 == 0 ? "badge.png" : "owner.gif", Location = here, X = me.X + i * 80, Y = me.Y, Size = 2 });
            Pictures.Add(new Placed { File = "badge.png", X = 0.2f, Y = 0.2f, Size = 160 });
        });
        steps.Add(() =>
        {
            Time("boosts check (every tick)", 2000, () => Boosts.Update());
            Time("5 world pictures (every frame)", 600, () => Pictures.DrawWorld(Game1.spriteBatch), true);
            Time("screen picture (every frame)", 600, () => Pictures.DrawScreen(Game1.spriteBatch), true);
            Time("today box refresh", 100, () => UpdateTodayText());
            Tracker.Track(Finder.People("linus").First());
            Time("arrow update (4 a second)", 200, () => Tracker.Update());
            _chat.Show("viewer: !where abigail", "Abigail is at Pierre's General Store right now, near the counter.");
            _chat.Show("viewer: !get pufferfish", string.Join(". ", Guide.Sources("(O)128")));
            UpdateTodayText();
            Time("screen overlay (every frame)", 300, () => DrawOverlay(Game1.spriteBatch), true);
            var warm = System.Diagnostics.Stopwatch.StartNew();
            Tracker.Warm();
            Log($"PERF read maps (during day fade)     {warm.ElapsedMilliseconds} ms");
            Time("start following someone", 5, () => Tracker.Track(Finder.People("linus").First()));
            Tracker.Stop();
            Time("search my stuff", 20, () => Finder.Items("a"));
            Time("search ready things", 20, () => Finder.Ready(""));
            Time("chat !where", 10, () => _chat.Answer(new ChatCommand("v", "where", "diamond", true)));
            Time("chat !get", 10, () => _chat.Answer(new ChatCommand("v", "get", "diamond", true)));
            foreach (var tab in new[] { Tab.People, Tab.Items, Tab.HowTo, Tab.Today, Tab.Pictures, Tab.Boosts })
            {
                var menu = new FinderMenu(this, tab);
                Time($"menu open: {tab} (every frame)", 120, () => menu.draw(Game1.spriteBatch), true);
                menu.exitThisMenu(false);
            }
            foreach (var item in Pictures.Here().ToList()) Pictures.Remove(item);
        });
        return steps;
    }
}
#endif
