#if SELFTEST
// Developer-only: the "anything" pages part of the self-test (VALLEYFINDER_ANY=1 runs only this).
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using StardewValley;
using StardewValley.Tools;

namespace ValleyFinder;

public partial class ModEntry
{
    List<Action> AnythingSteps()
    {
        var steps = new List<Action>();
        void Expect(string name, bool ok, string extra = "") => Log($"{(ok ? "ok  " : "FAIL")} {name} {extra}");
        GameLocation Here() => Game1.currentLocation;
        Farmer Me() => Game1.player;
        void Wait(int n) { for (int i = 0; i < n; i++) steps.Add(() => { }); }
        int Count(string id) => Me().Items.Where(i => i?.QualifiedItemId == id).Sum(i => i.Stack);
        void Empty()
        {
            Me().Items.Clear();
            while (Me().Items.Count < 12) Me().Items.Add(null);
        }
        Item Hold(string id, int stack = 1)
        {
            var item = ItemRegistry.Create(id, stack);
            Me().Items[0] = item;
            Me().CurrentToolIndex = 0;
            return item;
        }
        // a cut-out of the world around the farmer, for one sheet of looks
        var pictures = new List<(string, Color[])>();
        const int CutW = 320, CutH = 320;
        void Snap(string name)
        {
            var screen = Game1.game1.screen;
            var at = Game1.GlobalToLocal(Game1.viewport, Me().getStandingPosition()) * Game1.options.zoomLevel;
            var rect = new Rectangle(Math.Clamp((int)at.X - CutW / 2, 0, screen.Width - CutW), Math.Clamp((int)at.Y - CutH + 80, 0, screen.Height - CutH), CutW, CutH);
            var data = new Color[CutW * CutH];
            screen.GetData(0, rect, data, 0, data.Length);
            pictures.Add((name, data));
        }
        void SaveSheet(string name)
        {
            int columns = 5, rows = (pictures.Count + columns - 1) / columns;
            using var sheet = new Texture2D(Game1.graphics.GraphicsDevice, CutW * columns, CutH * rows);
            for (int i = 0; i < pictures.Count; i++)
                sheet.SetData(0, new Rectangle(i % columns * CutW, i / columns * CutH, CutW, CutH), pictures[i].Item2, 0, CutW * CutH);
            using var file = File.Create(Path.Combine(_out, name + ".png"));
            sheet.SaveAsPng(file, sheet.Width, sheet.Height);
            Log("sheet: " + string.Join(", ", pictures.Select(p => p.Item1)));
        }

        steps.Add(() => Game1.warpFarmer("Farm", 64, 20, 2));
        Wait(3);

        // ---- be, wear, resize
        void Look(string name, string form, int size, string worn, int facing = 2)
        {
            steps.Add(() =>
            {
                Empty();
                Looks.Form = form;
                Looks.Worn = worn;
                Looks.SetSize("Me", size);
                Me().faceDirection(facing);
            });
            steps.Add(() => Snap(name));
        }
        Look("plain", "", 2, "");
        Look("tiny", "", 0, "");
        Look("giant", "", 4, "");
        Look("giant-side", "", 4, "", 1);
        Look("big-left", "", 3, "", 3);
        Look("cow", "Farm:White Cow", 2, "", 1);
        Look("chicken", "Farm:White Chicken", 2, "");
        Look("slime", "Slime", 2, "");
        Look("junimo", "Junimo", 4, "");
        Look("pumpkin", "", 2, "(O)276");
        Look("chest", "", 2, "(BC)130");
        Look("fish-giant", "", 4, "(O)128");
        Look("pig-in-a-cake", "Farm:Pig", 2, "(O)221", 1);
        steps.Add(() => { Looks.Form = ""; Looks.Worn = ""; Looks.SetSize("Me", 2); Me().faceDirection(2); });
        steps.Add(() => { Expect("looks put back", Looks.Form == "" && Looks.Worn == "" && Looks.Size("Me") == 1f); SaveSheet("looks"); pictures.Clear(); });

        // ---- summon, hire, villager size
        NPC friend = null;
        steps.Add(() =>
        {
            friend = Villagers.All().First(n => n.Name == "Abigail");
            var problem = Villagers.Summon(friend);
            Expect("summon", problem == null && friend.currentLocation == Here() && Vector2.Distance(friend.Tile, Me().Tile) <= 2.5f, $"{problem} {friend.currentLocation?.Name} {friend.Tile}");
            Looks.SetSize("Villagers", 4);
        });
        Wait(1);
        steps.Add(() => { Expect("giant villagers", friend.Scale == 2.25f, friend.Scale.ToString()); Snap("giant-abigail"); Looks.SetSize("Villagers", 2); });
        Wait(1);
        steps.Add(() => Expect("villagers back to size", friend.Scale == 1f));
        bool ignored = false;
        steps.Add(() =>
        {
            friend = Villagers.All().First(n => n.Name == "Lewis");
            ignored = friend.ignoreScheduleToday;
            Expect("hire", Villagers.Hire(friend) == null && Villagers.Hired == friend && friend.currentLocation == Here());
        });
        steps.Add(() => Me().Position += new Vector2(384f, 128f));
        Wait(3);
        steps.Add(() => { Expect("sidekick keeps up", friend.currentLocation == Here() && Vector2.Distance(friend.Position, Me().Position) < 150f, Vector2.Distance(friend.Position, Me().Position).ToString()); Snap("sidekick"); });
        steps.Add(() => Game1.warpFarmer("Town", 29, 67, 2));
        Wait(4);
        steps.Add(() => Expect("sidekick comes to town", friend.currentLocation == Here() && Vector2.Distance(friend.Position, Me().Position) < 200f, $"{friend.currentLocation?.Name} {Vector2.Distance(friend.Position, Me().Position)}"));
        steps.Add(() =>
        {
            Villagers.Dismiss();
            Expect("sent home", Villagers.Hired == null && friend.ignoreScheduleToday == ignored && friend.currentLocation?.Name == friend.DefaultMap, $"{friend.currentLocation?.Name}/{friend.DefaultMap}");
        });

        // ---- plant anything
        Vector2 bed = default, bed2 = default;
        steps.Add(() => Game1.warpFarmer("Farm", 64, 20, 2));
        Wait(3);
        steps.Add(() =>
        {
            Empty();
            var free = Enumerable.Range(-3, 7).SelectMany(x => Enumerable.Range(1, 2).Select(y => Me().Tile + new Vector2(x, y)))
                .Where(t => Here().isTilePlaceable(t) && !Here().objects.ContainsKey(t) && !Here().terrainFeatures.ContainsKey(t)).ToList();
            bed = free[0];
            bed2 = free[free.Count - 1];
            Hold("(O)72", 3);
            Expect("plant a diamond", Plants.Sow(bed) == null && Count("(O)72") == 2 && Plants.At(bed) != null);
            Expect("one bush to a spot", Plants.Sow(bed) != null && Count("(O)72") == 2);
            Expect("not ready at once", !Plants.At(bed).Ready && Plants.Pick(Plants.At(bed)).Contains("needs"));
            Empty();
            Hold("(W)4");
            Expect("plant a sword", Plants.Sow(bed2) == null && Count("(W)4") == 0);
            Hold("(T)Pickaxe");
            Expect("tools aren't planted", Plants.Sow(Me().Tile + new Vector2(0, 3)) != null);
            Empty();
        });
        steps.Add(() => { using var world = File.Create(Path.Combine(_out, "bushes-young.png")); Game1.game1.screen.SaveAsPng(world, Game1.game1.screen.Width, Game1.game1.screen.Height); Log($"bushes at {bed} and {bed2}, me {Me().Tile}"); });
        steps.Add(() => Game1.stats.DaysPlayed += (uint)Plants.Days);
        Wait(1);
        void World(string name)
        {
            using var world = File.Create(Path.Combine(_out, name + ".png"));
            Game1.game1.screen.SaveAsPng(world, Game1.game1.screen.Width, Game1.game1.screen.Height);
        }
        steps.Add(() => World("bushes-ready"));
        steps.Add(() =>
        {
            var picked = Plants.Pick(Plants.At(bed));
            Expect("pick diamonds", Count("(O)72") == 3 && !Plants.At(bed).Ready, picked);
            Plants.Pick(Plants.At(bed2));
            Expect("pick a sword", Count("(W)4") == 1);
            Empty();
            Expect("dig up", Plants.Dig(Plants.At(bed)) == null && Count("(O)72") == 1 && Plants.At(bed) == null);
            Plants.Dig(Plants.At(bed2));
            Expect("sword back", Count("(W)4") == 1 && !Me().team.globalInventories["GazzaUK.ValleyFinder_Plants"].Any(i => i != null));
            Game1.stats.DaysPlayed -= (uint)Plants.Days;
            Empty();
        });

        // ---- throw anything
        int before = 0;
        steps.Add(() =>
        {
            Here().debris.Clear();
            Hold("(O)276", 2);
            Expect("throw", Antics.Throw(Me().getStandingPosition() + new Vector2(-192f, 0f)) == null && Count("(O)276") == 1 && Antics.InTheAir == 1);
        });
        Wait(3);
        steps.Add(() => Expect("it lands and stays", Antics.InTheAir == 0 && Here().debris.Any(d => d.item?.QualifiedItemId == "(O)276" && d.DroppedByPlayerID.Value == Me().UniqueMultiplayerID),
            $"(debris {Here().debris.Count}, held {Count("(O)276")})"));
        steps.Add(() =>
        {
            Here().debris.Clear();
            Empty();
            Hold("(O)72");
            var water = Enumerable.Range(-8, 17).SelectMany(x => Enumerable.Range(-8, 17).Select(y => new Vector2(x, y) + Me().Tile)).FirstOrDefault(t => Here().isTileOnMap(t) && Here().isWaterTile((int)t.X, (int)t.Y));
            if (water == default) water = new Vector2(-50f, -50f);
            before = Count("(O)72");
            // right off the edge of reach is fine: it only has to be somewhere that would swallow it
            Antics.Throw(water * 64f + new Vector2(32f, 32f));
        });
        Wait(3);
        steps.Add(() => Expect("nothing is lost to water or off the map", Count("(O)72") == 1 || Here().debris.Any(d => d.item?.QualifiedItemId == "(O)72"), $"(held {Count("(O)72")})"));

        Vector2 pond = default;
        steps.Add(() =>
        {
            var layer = Here().map.Layers[0];
            pond = Enumerable.Range(4, layer.LayerWidth - 8).SelectMany(x => Enumerable.Range(4, layer.LayerHeight - 8).Select(y => new Vector2(x, y)))
                .First(t => Here().isWaterTile((int)t.X, (int)t.Y) && Here().isWaterTile((int)t.X - 1, (int)t.Y)
                    && Here().isTilePassable(t + new Vector2(4, 0)) && !Here().isWaterTile((int)t.X + 4, (int)t.Y));
            Me().Position = (pond + new Vector2(4, 0)) * 64f;
        });
        Wait(2);
        steps.Add(() =>
        {
            Here().debris.Clear();
            Empty();
            Hold("(O)72");
            Expect("throw at water", Antics.Throw(pond * 64f + new Vector2(32f, 32f)) == null && Count("(O)72") == 0, $"{pond} from {Me().Tile}");
        });
        Wait(3);
        steps.Add(() => { Expect("it comes back from the water", Count("(O)72") == 1 && !Here().debris.Any(d => d.item?.QualifiedItemId == "(O)72"), $"(held {Count("(O)72")})"); Empty(); });
        steps.Add(() => Me().Position = new Vector2(64, 20) * 64f);
        Wait(1);

        // ---- sit anywhere
        steps.Add(() => { Empty(); Me().Stamina = 20; Me().faceDirection(2); Expect("sit", Antics.SitToggle() == null && Antics.Sitting); });
        Wait(2);
        steps.Add(() => { Expect("resting", Antics.Sitting && Me().Stamina > 20 && Me().FarmerSprite.CurrentFrame == 107, $"stamina {Me().Stamina} frame {Me().FarmerSprite.CurrentFrame}"); Snap("sitting"); Antics.SitToggle(); });
        steps.Add(() => Expect("stand", !Antics.Sitting));

        // ---- fish anywhere
        int caught = 0;
        int Held() => Me().Items.Where(i => i != null && i is not FishingRod).Sum(i => i.Stack);
        steps.Add(() =>
        {
            Empty();
            Hold("(T)BambooPole");
            Expect("off until switched on", !Antics.FishClick(Me().Tile + new Vector2(3, 0)));
            Antics.FishAnywhere = true;
            Expect("cast on dry land", Antics.FishClick(Me().Tile + new Vector2(3, 0)) && Antics.Float != null);
        });
        for (int i = 0; i < 8; i++)
            steps.Add(() =>
            {
                var wait = (int)typeof(Antics).GetField("_wait", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).GetValue(Antics);
                if (caught == 0 && Antics.Float != null && wait < 0)
                {
                    Snap("fishing");
                    Antics.FishClick(Me().Tile + new Vector2(3, 0));
                    caught = Held();
                }
            });
        steps.Add(() => { Expect("caught something", caught > 0 && Antics.Float == null, string.Join(",", Me().Items.Where(i => i != null).Select(i => i.DisplayName))); Antics.FishAnywhere = false; Empty(); });

        // ---- build anything
        Vector2 Spot(string type)
        {
            var layer = Here().map.Layers[0];
            return Enumerable.Range(2, layer.LayerWidth - 12).SelectMany(x => Enumerable.Range(8, layer.LayerHeight - 18).Select(y => new Vector2(x, y)))
                .OrderBy(t => Vector2.Distance(t, Me().Tile)).First(t => Builder.Problem(type, t) == null);
        }
        Vector2 shed = default;
        int standing = 0;
        foreach (var map in new[] { "Farm", "Town" })
        {
            steps.Add(() => Game1.warpFarmer(map, map == "Farm" ? 64 : 29, map == "Farm" ? 20 : 67, 2));
            Wait(3);
            steps.Add(() =>
            {
                standing = Here().buildings.Count;
                shed = Spot("Shed");
                var problem = Builder.Build("Shed", shed);
                var built = Here().getBuildingAt(shed);
                Expect($"build on {map}", problem == null && built?.GetIndoors() != null && Here().buildings.Count == standing + 1, problem);
                Expect("not on top of itself", Builder.Build("Shed", shed) != null);
                built.GetIndoors().objects.Add(new Vector2(3, 5), ItemRegistry.Create<StardewValley.Object>("(BC)12"));
                Expect("won't take down with something inside", Builder.TakeDown(shed) != null && Here().buildings.Count == standing + 1);
                built.GetIndoors().objects.Remove(new Vector2(3, 5));
            });
            steps.Add(() =>
            {
                var inside = Here().getBuildingAt(shed).GetIndoors();
                Expect($"its door leads back to {map}", inside.warps.Count > 0 && inside.warps[0].TargetName == Here().NameOrUniqueName, inside.warps.FirstOrDefault()?.TargetName);
                using var world = File.Create(Path.Combine(_out, "built-" + map + ".png"));
                Game1.game1.screen.SaveAsPng(world, Game1.game1.screen.Width, Game1.game1.screen.Height);
                Expect($"take down on {map}", Builder.TakeDown(shed) == null && Here().buildings.Count == standing);
            });
        }
        steps.Add(() => Game1.warpFarmer("Farm", 64, 20, 2));
        Wait(3);
        steps.Add(() =>
        {
            var old = Here().buildings.First(b => b.buildingType.Value == "Farmhouse");
            Expect("won't take down your own buildings", Builder.TakeDown(new Vector2(old.tileX.Value + 1, old.tileY.Value + 1)) != null && Here().buildings.Contains(old));
            var kinds = Builder.Kinds();
            Log($"buildings on offer: {kinds.Count}: {string.Join(", ", kinds.Select(k => k.Name))}");
        });

        // ---- cook anything
        steps.Add(() =>
        {
            Empty();
            Log($"recipes: {Kitchen.Recipes().Count}, learned {Kitchen.LearnAll()}");
            var message = Kitchen.Cook("Fried Egg", false, out bool worked);
            Expect("cook free", worked && Count("(O)194") == 1, message);
            Empty();
            Kitchen.Cook("Fried Egg", true, out worked);
            Expect("needs ingredients when asked", !worked && Count("(O)194") == 0);
            Hold("(O)176");
            Kitchen.Cook("Fried Egg", true, out worked);
            Expect("uses ingredients", worked && Count("(O)176") == 0 && Count("(O)194") == 1);
            Empty();
        });
        steps.Add(() =>
        {
            var dish = Kitchen.Invent("Zoom Pie", "(O)608", new[] { "Speed", "Luck" });
            Log("dish says: " + dish.getDescription().Replace("\r", "").Replace("\n", " / "));
            Expect("carrying it does nothing", Relics.IsRelic(dish));
            Hold("(O)608");
            Me().Items[0] = dish;
            Me().eatObject(dish, overrideFullness: true);
        });
        Wait(6);
        steps.Add(() => Expect("eating gives its powers", Me().buffs.IsApplied("GazzaUK.ValleyFinder_RelicSpeed") && Me().buffs.IsApplied("GazzaUK.ValleyFinder_RelicLuck")));
        steps.Add(() => Relics.ClearMeals());
        Wait(1);
        steps.Add(() => Expect("gone the next day", !Me().buffs.IsApplied("GazzaUK.ValleyFinder_RelicSpeed")));

        // ---- the throw and sit keys, pressed for real
        var input = typeof(Game1).GetField("input", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public).GetValue(null);
        var press = input.GetType().GetMethod("OverrideButton");
        void Tap(StardewModdingAPI.SButton button) { steps.Add(() => press.Invoke(input, new object[] { button, true })); Wait(1); }
        steps.Add(() => { Empty(); Hold("(O)276", 2); });
        steps.Add(() => press.Invoke(input, new object[] { StardewModdingAPI.SButton.G, true }));
        steps.Add(() => Expect("G throws", Count("(O)276") == 1));
        Wait(3);
        Tap(StardewModdingAPI.SButton.H);
        steps.Add(() => Expect("H sits", Antics.Sitting));
        Tap(StardewModdingAPI.SButton.H);
        steps.Add(() => { Expect("H stands", !Antics.Sitting); Empty(); Here().debris.Clear(); });

        steps.Add(() => SaveSheet("scenes"));

        // ---- every page of the Magic tab
        foreach (var page in Enum.GetValues<MagicPage>())
            steps.Add(() =>
            {
                var menu = new FinderMenu(this, Tab.Magic);
                typeof(FinderMenu).GetField("_magicPage", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic).SetValue(null, page);
                Render("page-" + (int)page + "-" + page.ToString().ToLowerInvariant(), menu);
                Game1.keyboardDispatcher.Subscriber = null;
            });
        steps.Add(() =>
        {
            typeof(FinderMenu).GetField("_cookInvent", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic).SetValue(null, true);
            Render("page-9-invent", new FinderMenu(this, Tab.Magic));
            Game1.keyboardDispatcher.Subscriber = null;
        });
        return steps;
    }
}
#endif
