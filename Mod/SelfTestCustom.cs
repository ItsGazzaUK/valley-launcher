#if SELFTEST
// Developer-only: the Customise tab part of the self-test (VALLEYFINDER_CUSTOM=1 runs only this).
using Microsoft.Xna.Framework;
using StardewValley;
using StardewValley.Menus;

namespace ValleyFinder;

public partial class ModEntry
{
    List<Action> CustomSteps()
    {
        var steps = new List<Action>();
        void Expect(string name, bool ok, string extra = "") => Log($"{(ok ? "ok  " : "FAIL")} {name} {extra}");
        GameLocation Here() => Game1.currentLocation;
        void Wait(int n) { for (int i = 0; i < n; i++) steps.Add(() => { }); }
        void Shot(string name)
        {
            using var world = File.Create(Path.Combine(_out, name + ".png"));
            Game1.game1.screen.SaveAsPng(world, Game1.game1.screen.Width, Game1.game1.screen.Height);
        }
        string Square(Vector2 t) => string.Join("|", new[] { "Back", "Buildings", "Front" }.Select(l =>
            Here().map.GetLayer(l).Tiles[(int)t.X, (int)t.Y] is { } tile ? $"{tile.TileSheet.Id}~{tile.TileIndex}" : "-"));

        steps.Add(() => Game1.warpFarmer("Town", 29, 67, 2));
        Wait(3);

        // ---- map painter
        Vector2 from = default, to = default, to2 = default;
        string source = "", before = "", before2 = "";
        steps.Add(() =>
        {
            var town = Here();
            var all = new List<Vector2>();
            for (int x = 15; x < 50; x++) for (int y = 55; y < 80; y++) all.Add(new Vector2(x, y));
            from = all.First(t => town.map.GetLayer("Buildings").Tiles[(int)t.X, (int)t.Y] != null);
            var open = all.Where(t => town.isTilePlaceable(t) && !town.objects.ContainsKey(t) && !town.terrainFeatures.ContainsKey(t)
                && town.map.GetLayer("Buildings").Tiles[(int)t.X, (int)t.Y] == null).ToList();
            to = open[3];
            to2 = open[40];
            source = Square(from);
            before = Square(to);
            before2 = Square(to2);
            Painter.Toggle();
            Expect("painter on", Painter.Active && MapPainter.Count(town) == 0);
            Painter.Paint(to);
            Expect("nothing to paint until a square is copied", Square(to) == before && MapPainter.Count(town) == 0);
            Painter.Pick(from);
            Painter.Paint(to);
            Expect("painted", Square(to).Split('|')[1] == source.Split('|')[1] && Square(to) != before, $"{before} -> {Square(to)} (from {source})");
            Painter.Paint(to2);
            Expect("painted again", MapPainter.Count(town) == 2);
            Expect("painted wall blocks", !town.isTilePassable(new xTile.Dimensions.Location((int)to.X, (int)to.Y), Game1.viewport) || town.map.GetLayer("Buildings").Tiles[(int)to.X, (int)to.Y] != null);
            Painter.Erase(to);
            Expect("rubbed out", town.map.GetLayer("Buildings").Tiles[(int)to.X, (int)to.Y] == null && town.map.GetLayer("Back").Tiles[(int)to.X, (int)to.Y] != null, Square(to));
            Expect("undo the rub out", Painter.Undo() && Square(to).Split('|')[1] == source.Split('|')[1]);
            Expect("undo the paint", Painter.Undo() && Square(to2) == before2 && MapPainter.Count(town) == 1, Square(to2));
            Painter.Paint(to2);
        });
        // the game swaps in a fresh copy of a map at times: the paint must come back
        steps.Add(() => Here().loadMap(Here().mapPath.Value, force_reload: true));
        Wait(1);
        steps.Add(() => Expect("paint survives a fresh map", Square(to).Split('|')[1] == source.Split('|')[1] && Square(to2).Split('|')[1] == source.Split('|')[1], Square(to)));
        steps.Add(() => { Hide(); Shot("paint-town"); });
        void Hide() { }
        steps.Add(() =>
        {
            Painter.Clear();
            Expect("map back to normal", Square(to) == before && Square(to2) == before2 && MapPainter.Count(Here()) == 0, $"{Square(to)} was {before}");
            Painter.Off();
        });

        // ---- real button presses, sent through SMAPI so the mod's own key and click handling runs
        var input = typeof(Game1).GetField("input", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public).GetValue(null);
        var press = input.GetType().GetMethod("OverrideButton");
        // where each press landed, so a pointer moved by hand can't pass for a fault (or the other way round)
        Helper.Events.Input.ButtonPressed += (_, e) => Log($"  press {e.Button} on {e.Cursor.Tile} at screen {e.Cursor.ScreenPixels}");
        void Tap(StardewModdingAPI.SButton button) { steps.Add(() => press.Invoke(input, new object[] { button, true })); Wait(1); }
        // the pointer itself can't be moved from here, so each press is checked on the square under it.
        // Walking the farmer moves the camera, which puts a different square under the pointer
        Vector2 Under() => Helper.Input.GetCursorPosition().Tile;
        Vector2 first = default, second = default;
        string copied = "", was = "";
        Tap(StardewModdingAPI.SButton.F8);
        steps.Add(() => Expect("F8 starts painting", Painter.Active));
        steps.Add(() => { first = Under(); copied = Square(first); });
        Tap(StardewModdingAPI.SButton.MouseRight);
        steps.Add(() => Expect("right click copies", Painter.Brush != null && Painter.Brush[0] == copied.Split('|')[0], $"{first}: {string.Join("|", Painter.Brush ?? Array.Empty<string>())} from {copied}"));
        steps.Add(() => Game1.player.Position += new Vector2(-4 * 64f, 3 * 64f));
        Wait(2);
        steps.Add(() => { second = Under(); was = Square(second); });
        Tap(StardewModdingAPI.SButton.MouseLeft);
        steps.Add(() => Expect("left click paints", second != first && MapPainter.Count(Here()) == 1 && Square(second).Split('|')[0] == copied.Split('|')[0], $"{second}: {was} -> {Square(second)}"));
        Tap(StardewModdingAPI.SButton.Delete);
        steps.Add(() => Expect("delete rubs out", Square(second).Split('|')[1] == "-" && Square(second).Split('|')[2] == "-", Square(second)));
        Tap(StardewModdingAPI.SButton.Z);
        // nothing there to rub out, so undo takes back the paint
        steps.Add(() => Expect("z undoes", Square(second) == was, $"{Square(second)} was {was}"));
        Tap(StardewModdingAPI.SButton.F8);
        steps.Add(() => { Expect("F8 stops painting", !Painter.Active); Painter.Clear(); Expect("then back to normal", Square(second) == was, $"{Square(second)} was {was}"); });

        var spot = Vector2.Zero;
        steps.Add(() =>
        {
            Game1.player.Items.Clear();
            while (Game1.player.Items.Count < 12) Game1.player.Items.Add(null);
            Game1.player.Items[0] = ItemRegistry.Create("(F)0");
            Game1.player.CurrentToolIndex = 0;
            spot = Under();
        });
        Tap(StardewModdingAPI.SButton.F6);
        steps.Add(() => Expect("F6 turns place anywhere on", Placing.Active));
        Tap(StardewModdingAPI.SButton.MouseLeft);
        steps.Add(() => Expect("left click puts the chair down", Here().furniture.Any(f => f.TileLocation == spot) && Game1.player.Items[0] == null, spot.ToString()));
        Tap(StardewModdingAPI.SButton.MouseMiddle);
        steps.Add(() => Expect("middle click picks it up", !Here().furniture.Any(f => f.TileLocation == spot) && Game1.player.Items.Any(i => i?.QualifiedItemId == "(F)0")));
        Tap(StardewModdingAPI.SButton.F6);
        steps.Add(() =>
        {
            Expect("F6 turns it off", !Placing.Active);
            Game1.player.Items[0] = Relics.Create("Blinker", "(O)64", Array.Empty<string>(), "Blink");
            Game1.player.CurrentToolIndex = 0;
            // off the grid, so jumping to a square shows
            Game1.player.Position += new Vector2(13f, 7f);
        });
        Wait(1);
        Tap(StardewModdingAPI.SButton.MouseLeft);
        steps.Add(() =>
        {
            Expect("left click with a made item blinks", Game1.player.Position.X % 64f == 0f && Game1.player.Position.Y % 64f == 0f, Game1.player.Position.ToString());
            Game1.player.Items[0] = null;
        });

        // ---- screen and world settings
        var textBefore = Color.White;
        var waterBefore = Color.White;
        steps.Add(() =>
        {
            textBefore = Game1.textColor;
            waterBefore = Here().waterColor.Value;
            Config.GameTextColour = "9C1F5A";
            Config.WaterColour = "FF78C8";
            Config.ScreenFilter = 2;
        });
        Wait(2);
        steps.Add(() =>
        {
            Expect("text colour on", Game1.textColor == new Color(0x9C, 0x1F, 0x5A), Game1.textColor.ToString());
            Expect("water colour on", Here().waterColor.Value != waterBefore, Here().waterColor.Value.ToString());
            Shot("pink-town");
            Config.GameTextColour = "";
            Config.WaterColour = "";
            Config.ScreenFilter = 0;
        });
        Wait(1);
        steps.Add(() => Expect("both put back", Game1.textColor == textBefore && Here().waterColor.Value == waterBefore, $"{Game1.textColor} {Here().waterColor.Value} was {waterBefore}"));
        steps.Add(() => Config.HideHud = true);
        Wait(1);
        steps.Add(() => { Expect("HUD hidden", !Game1.displayHUD); Config.HideHud = false; });
        Wait(1);
        steps.Add(() => Expect("HUD back", Game1.displayHUD));
        int startTime = 0;
        steps.Add(() => { Config.DaySpeed = 2; startTime = Game1.gameTimeInterval = 0; });
        steps.Add(() =>
        {
            // 45 ticks at double speed is about 1500 of the clock's milliseconds, not 750
            Expect("double speed", Game1.gameTimeInterval > 1100 || Game1.timeOfDay % 100 != 0, $"{Game1.gameTimeInterval}");
            Config.DaySpeed = 1;
        });
        steps.Add(() =>
        {
            ValleyFinder.Customise.SetWeather("Storm");
            Expect("weather chosen", Game1.weatherForTomorrow == "Storm" && Game1.netWorldState.Value.WeatherForTomorrow == "Storm");
        });

        // ---- the vanilla screens the buttons open
        steps.Add(() => Game1.activeClickableMenu = new CharacterCustomization(CharacterCustomization.Source.Wizard));
        steps.Add(() => { Expect("looks screen", Game1.activeClickableMenu is CharacterCustomization); Render2("menu-looks", Game1.activeClickableMenu); Game1.activeClickableMenu = null; });
        foreach (var shop in new[] { "Furniture Catalogue", "Catalogue" })
        {
            steps.Add(() => Utility.TryOpenShopMenu(shop, ownerName: null));
            steps.Add(() => { Expect(shop, Game1.activeClickableMenu is ShopMenu); Game1.activeClickableMenu = null; });
        }
        steps.Add(() => Game1.activeClickableMenu = new DyeMenu());
        steps.Add(() => { Expect("dye screen", Game1.activeClickableMenu is DyeMenu); Game1.activeClickableMenu.emergencyShutDown(); Game1.activeClickableMenu = null; });
        steps.Add(() => Game1.activeClickableMenu = new CarpenterMenu("Robin"));
        Wait(2);
        steps.Add(() => { Expect("buildings screen", Game1.activeClickableMenu is CarpenterMenu); Game1.activeClickableMenu.exitThisMenu(false); Game1.activeClickableMenu = null; Game1.globalFade = false; Game1.viewportFreeze = false; Game1.displayHUD = true; });
        Wait(3);

        // ---- the menu pages
        foreach (var page in new[] { CustomPage.Colours, CustomPage.Screen, CustomPage.Map, CustomPage.Farm, CustomPage.World, CustomPage.Friends })
            steps.Add(() =>
            {
                var menu = new FinderMenu(this, Tab.Colours);
                typeof(FinderMenu).GetField("_customPage", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic).SetValue(null, page);
                Render("custom-" + page.ToString().ToLowerInvariant(), menu);
                Game1.keyboardDispatcher.Subscriber = null;
            });

        // ---- playing together
        int cabins = 0, farmhands = 0;
        steps.Add(() =>
        {
            cabins = Hosting.Cabins;
            farmhands = Game1.netWorldState.Value.farmhandData.Length;
            var problem = Hosting.AddCabin();
            Expect("free cabin", problem == null && Hosting.Cabins == cabins + 1, problem);
        });
        Wait(2);
        steps.Add(() => Expect("the cabin has room for a friend", Game1.netWorldState.Value.farmhandData.Length == farmhands + 1,
            $"({farmhands} -> {Game1.netWorldState.Value.farmhandData.Length})"));
        steps.Add(() =>
        {
            Expect("not open to start with", !Hosting.Open);
            var problem = Hosting.Start();
            Expect("farm opened", problem == null && Hosting.Open, problem);
        });
        Wait(12);
        steps.Add(() =>
        {
            Expect("running, invite only", Hosting.Open && Game1.server.connected() && !Hosting.FriendsOnly && Game1.serverHost != null);
            Log($"invite code arrived: {Hosting.InviteCode != null}; players: {string.Join(",", Hosting.Players())}; local address found: {Hosting.LocalAddresses().Contains('.')}");
        });
        steps.Add(() =>
        {
            var menu = new FinderMenu(this, Tab.Colours);
            Render("custom-friends-open", menu);
            Game1.keyboardDispatcher.Subscriber = null;
        });
        steps.Add(() => { Game1.server.stopServer(); Game1.server = null; Game1.multiplayerMode = 0; });
        return steps;
    }
}
#endif
