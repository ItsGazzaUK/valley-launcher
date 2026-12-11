#if SELFTEST
// Developer-only: the butlers (VALLEYFINDER_BUTLER=1 runs only this).
using Microsoft.Xna.Framework;
using StardewValley;
using StardewValley.Objects;
using StardewValley.TerrainFeatures;
using SObject = StardewValley.Object;

namespace ValleyFinder;

public partial class ModEntry
{
    List<Action> ButlerSteps()
    {
        var steps = new List<Action>();
        void Expect(string name, bool ok, string extra = "") => Log($"{(ok ? "ok  " : "FAIL")} {name} {extra}");
        void Wait(int n) { for (int i = 0; i < n; i++) steps.Add(() => { }); }
        GameLocation Here() => Game1.currentLocation;
        Farmer Me() => Game1.player;
        int Count(string id) => Me().Items.Where(i => i?.QualifiedItemId == id).Sum(i => i.Stack);
        void Shot(string name)
        {
            using var world = File.Create(Path.Combine(_out, name + ".png"));
            Game1.game1.screen.SaveAsPng(world, Game1.game1.screen.Width, Game1.game1.screen.Height);
        }

        steps.Add(() => Game1.warpFarmer("Farm", 64, 20, 2));
        Wait(3);

        var spots = new List<Vector2>();
        GameLocation farm = null;
        Vector2 ripe = default, regrow = default, bare = default, keg = default, wild = default, weed = default, twig = default, stone = default, ore = default;
        string seed = null;
        long animal = 987654321012L;
        HoeDirt Dirt(Vector2 t) => farm.terrainFeatures.TryGetValue(t, out var f) ? f as HoeDirt : null;
        void Soil(Vector2 t, string cropSeed, bool grown)
        {
            var dirt = new HoeDirt(HoeDirt.dry, farm);
            farm.terrainFeatures[t] = dirt;
            if (cropSeed == null) return;
            dirt.crop = new Crop(cropSeed, (int)t.X, (int)t.Y, farm);
            if (grown) dirt.crop.growCompletely();
        }

        // ---- the list itself
        steps.Add(() =>
        {
            farm = Here();
            Me().modData.Remove("GazzaUK.ValleyFinder/Butlers");
            Me().modData["GazzaUK.ValleyFinder/Butler"] = "1";
            Butlers.Reset();
            Expect("the old single butler carries over", Butlers.All.Count == 1 && Butlers.All[0].Jobs.SetEquals(new[] { "Drops", "Water" }));
            while (Butlers.Add() != null) { }
            Expect("six at most", Butlers.All.Count == 6 && Butlers.All.Select(b => b.Colour).Distinct().Count() == 6);
            while (Butlers.All.Count > 0) Butlers.Remove(Butlers.All[0]);
            Expect("all sent away", Butlers.All.Count == 0 && !Me().modData.ContainsKey("GazzaUK.ValleyFinder/Butlers"));
        });

        // everything the farm's chests (and those in its buildings) hold of an item
        IEnumerable<GameLocation> Homes() => new[] { farm, Utility.getHomeOfFarmer(Me()) }.Concat(farm.buildings.Select(b => b.GetIndoors())).Where(l => l != null).Distinct();
        int InChests(string id) => Homes().SelectMany(l => l.objects.Values.OfType<Chest>()).SelectMany(c => c.GetItemsForPlayer()).Where(i => i?.QualifiedItemId == id).Sum(i => i.Stack);
        var before = new Dictionary<string, int>();
        int Gained(string id) => InChests(id) - before.GetValueOrDefault(id);
        var loot = new[] { "(O)390", "(O)24", "(O)260", "(O)348", "(O)16" };

        // ---- every job
        steps.Add(() =>
        {
            Me().increaseBackpackSize(36 - Me().MaxItems);
            for (int i = 0; i < Me().Items.Count; i++) Me().Items[i] = null;
            spots = Enumerable.Range(-6, 13).SelectMany(x => Enumerable.Range(1, 5).Select(y => Me().Tile + new Vector2(x, y)))
                .Where(t => farm.isTilePlaceable(t) && !farm.objects.ContainsKey(t) && !farm.terrainFeatures.ContainsKey(t) && farm.GetFurnitureAt(t) == null)
                .ToList();
            Log($"clear squares near the farmer: {spots.Count}");
            var season = farm.GetSeason();
            // a seed that grows now, so planting can be tried whatever the save's date
            seed = new[] { "472", "480", "490", "487", "494", "299", "425" }.FirstOrDefault(s => Crop.TryGetData(s, out var d) && d.Seasons.Contains(season));
            Log($"season={season} seed={seed}");
            ripe = spots[0]; regrow = spots[1]; bare = spots[2]; keg = spots[3]; wild = spots[4]; weed = spots[5]; twig = spots[6]; stone = spots[7]; ore = spots[8];
            Soil(ripe, "472", true);
            Soil(regrow, "482", true);
            Soil(bare, null, false);
            var machine = ItemRegistry.Create<SObject>("(BC)12");
            machine.TileLocation = keg;
            machine.heldObject.Value = ItemRegistry.Create<SObject>("(O)348");
            machine.readyForHarvest.Value = true;
            machine.Location = farm;
            farm.objects[keg] = machine;
            var leek = ItemRegistry.Create<SObject>("(O)16");
            leek.IsSpawnedObject = true;
            leek.TileLocation = wild;
            farm.objects[wild] = leek;
            foreach (var (tile, id) in new[] { (weed, "(O)674"), (twig, "(O)294"), (stone, "(O)343"), (ore, "(O)751") })
            {
                var junk = ItemRegistry.Create<SObject>(id);
                junk.TileLocation = tile;
                junk.Location = farm;
                farm.objects[tile] = junk;
            }
            var hen = new FarmAnimal("White Chicken", animal, Me().UniqueMultiplayerID);
            hen.Position = spots[9] * 64f;
            farm.animals[animal] = hen;
            if (seed != null) Me().Items[0] = ItemRegistry.Create("(O)" + seed, 3);
            // a chest by the work, and a backpack with no space at all, which must not matter
            farm.objects[spots[10]] = new Chest(true) { TileLocation = spots[10] };
            for (int i = 1; i < Me().Items.Count; i++) Me().Items[i] = ItemRegistry.Create("(W)4");
            foreach (var id in loot) before[id] = InChests(id);
            Game1.createItemDebris(ItemRegistry.Create("(O)390", 7), (Me().Tile + new Vector2(-5f, 0f)) * 64f, -1);

            var butler = Butlers.Add();
            butler.Jobs.Clear();
            foreach (var (id, _) in Butlers.Jobs) butler.Jobs.Add(id);
            butler.Reach = 1;
            Butlers.Save();
        });
        Wait(90);
        steps.Add(() =>
        {
            var b = Butlers.All[0];
            Log("done: " + string.Join(", ", b.Done.Select(p => $"{p.Key} {p.Value}")));
            Expect("picks up drops into a chest", Gained("(O)390") >= 7 && Count("(O)390") == 0, $"chest +{Gained("(O)390")}, backpack {Count("(O)390")}");
            Expect("harvests into a chest", (Dirt(ripe) is { crop: null } || Dirt(ripe)?.crop?.fullyGrown.Value == false) && Gained("(O)24") >= 1 && Count("(O)24") == 0, $"parsnips +{Gained("(O)24")}");
            Expect("a regrowing crop stays", Dirt(regrow)?.crop != null && !Dirt(regrow).readyForHarvest() && Gained("(O)260") > 0 && Count("(O)260") == 0, $"peppers +{Gained("(O)260")}");
            Expect("the farmer isn't made to act it out", Me().CanMove && !Me().FarmerSprite.PauseForSingleAnimation);
            Expect("empties machines", !farm.objects[keg].readyForHarvest.Value && farm.objects[keg].heldObject.Value == null && Gained("(O)348") == 1 && Count("(O)348") == 0);
            Expect("gathers forage", !farm.objects.ContainsKey(wild) && Gained("(O)16") >= 1 && Count("(O)16") == 0, $"+{Gained("(O)16")}");
            Expect("clears weeds, twigs and plain rocks", !farm.objects.ContainsKey(weed) && !farm.objects.ContainsKey(twig) && !farm.objects.ContainsKey(stone));
            Expect("leaves ore alone", farm.objects.ContainsKey(ore));
            Expect("waters", spots.Select(Dirt).Where(d => d?.crop != null && d.needsWatering()).All(d => d.state.Value == HoeDirt.watered), $"watered {b.Count("Water")}");
            Expect("plants seeds from the backpack", seed == null || Dirt(bare)?.crop != null, seed == null ? "(no seed for this season)" : $"left {Count("(O)" + seed)}");
            Expect("pets animals", farm.animals[animal].wasPet.Value || farm.animals[animal].wasAutoPet.Value);
            Shot("butler-jobs");
            farm.animals.Remove(animal);
            // every sword still there, and nothing new beside them (the seeds got planted)
            Expect("backpack left as it was", Me().Items.Count(i => i?.QualifiedItemId == "(W)4") == Me().Items.Count - 1 && Me().Items.Where(i => i != null).All(i => i.QualifiedItemId == "(W)4"),
                string.Join(",", Me().Items.Where(i => i != null).GroupBy(i => i.QualifiedItemId).Select(g => $"{g.Key}x{g.Count()}")));
        });

        // ---- the chest it's told to use, no room anywhere, and the backpack if wanted
        Vector2 far = default;
        steps.Add(() =>
        {
            for (int i = 0; i < Me().Items.Count; i++) Me().Items[i] = null;
            far = spots[^1];
            farm.objects.Remove(far);
            farm.objects[far] = new Chest(true) { TileLocation = far };
            farm.debris.Clear();
            // a fresh one, with no half-finished job from the part before
            while (Butlers.All.Count > 0) Butlers.Remove(Butlers.All[0]);
            var butler = Butlers.Add();
            butler.Jobs.Remove("Water");
            butler.Reach = 1;
            Butlers.Choose(butler, Butlers.Pointing.Chest);
            Expect("not a chest", Butlers.Point(bare) != null && Butlers.Choosing == Butlers.Pointing.Chest);
            Expect("chest picked", Butlers.Point(far) == null && butler.ChestWhere == "Farm" && butler.ChestX == (int)far.X);
            Game1.createItemDebris(ItemRegistry.Create("(O)382", 5), Me().getStandingPosition() + new Vector2(-320f, 64f), -1);
        });
        Wait(14);
        steps.Add(() => Expect("loot goes to that chest", ((Chest)farm.objects[far]).GetItemsForPlayer().Where(i => i?.QualifiedItemId == "(O)382").Sum(i => i.Stack) == 5,
            $"in it: {string.Join(",", ((Chest)farm.objects[far]).GetItemsForPlayer().Where(i => i != null).Select(i => i.QualifiedItemId))}; backpack {Count("(O)382")}; lying {farm.debris.Count(d => d.item?.QualifiedItemId == "(O)382")} at {farm.debris.FirstOrDefault(d => d.item?.QualifiedItemId == "(O)382")?.Chunks.FirstOrDefault()?.position.Value}; butler {Butlers.All[0].Body.Feet} task {Butlers.All[0].Task?.Job} busy {Butlers.All[0].Busy} jobs {string.Join("+", Butlers.All[0].Jobs)} menu {Game1.activeClickableMenu?.GetType().Name ?? "none"} event {Game1.eventUp}; me {Me().Position}; other chests {InChests("(O)382")}"));
        var removed = new List<(GameLocation, Vector2, StardewValley.Object)>();
        steps.Add(() =>
        {
            foreach (var home in Homes())
                foreach (var pair in home.objects.Pairs.Where(p => p.Value is Chest).ToList())
                {
                    removed.Add((home, pair.Key, pair.Value));
                    home.objects.Remove(pair.Key);
                }
            farm.debris.Clear();
            Game1.createItemDebris(ItemRegistry.Create("(O)380", 3), Me().getStandingPosition() + new Vector2(-320f, 64f), -1);
        });
        Wait(14);
        steps.Add(() =>
        {
            Expect("with no chest it leaves things lying", farm.debris.Any(d => d.item?.QualifiedItemId == "(O)380") && Count("(O)380") == 0);
            Butlers.All[0].ToBackpack = true;
            // a fresh drop, so it isn't one it has already given up on
            farm.debris.Clear();
            Game1.createItemDebris(ItemRegistry.Create("(O)378", 3), Me().getStandingPosition() + new Vector2(-320f, 64f), -1);
        });
        Wait(14);
        steps.Add(() =>
        {
            Expect("into my backpack when told to", Count("(O)378") == 3, $"{Count("(O)378")}");
            foreach (var (home, tile, chest) in removed) home.objects[tile] = chest;
            Butlers.All[0].ToBackpack = false;
        });

        // ---- clicking where it should work, with a real mouse button press
        var input = typeof(Game1).GetField("input", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public).GetValue(null);
        var press = input.GetType().GetMethod("OverrideButton");
        Vector2 pointed = default;
        steps.Add(() => { Butlers.Choose(Butlers.All[0], Butlers.Pointing.Post); });
        steps.Add(() => Shot("butler-choosing"));
        steps.Add(() => { pointed = Helper.Input.GetCursorPosition().Tile; press.Invoke(input, new object[] { StardewModdingAPI.SButton.MouseLeft, true }); });
        Wait(1);
        steps.Add(() =>
        {
            var b = Butlers.All[0];
            Expect("a click tells it where to work", b.Stays && b.Where == "Farm" && new Vector2(b.X, b.Y) == pointed && Butlers.Choosing == Butlers.Pointing.None, $"({b.X}, {b.Y}) pointed {pointed}");
            Butlers.Choose(b, Butlers.Pointing.Post);
            press.Invoke(input, new object[] { StardewModdingAPI.SButton.MouseRight, true });
        });
        Wait(1);
        steps.Add(() => Expect("right click cancels", Butlers.Choosing == Butlers.Pointing.None && new Vector2(Butlers.All[0].X, Butlers.All[0].Y) == pointed));

        // ---- several at once never do the same square twice
        int dry = 0;
        List<Vector2> Dry() => farm.terrainFeatures.Pairs.Where(p => p.Value is HoeDirt { crop: not null } d && d.state.Value == HoeDirt.dry && d.needsWatering()
            && Math.Abs(p.Key.X - Me().Tile.X) <= 6 && Math.Abs(p.Key.Y - Me().Tile.Y) <= 6).Select(p => p.Key).ToList();
        steps.Add(() =>
        {
            while (Butlers.All.Count > 0) Butlers.Remove(Butlers.All[0]);
            foreach (var pair in farm.terrainFeatures.Pairs)
                if (pair.Value is HoeDirt d) d.state.Value = HoeDirt.dry;
            dry = Dry().Count;
            for (int i = 0; i < 4; i++) { var b = Butlers.Add(); b.Jobs.Clear(); b.Jobs.Add("Water"); }
            Butlers.Save();
        });
        Wait(1);
        steps.Add(() => Shot("butler-four"));
        Wait(30);
        steps.Add(() =>
        {
            int done = Butlers.All.Sum(b => b.Count("Water"));
            Expect("four share the watering", Dry().Count == 0 && done == dry && Butlers.All.Count(b => b.Count("Water") > 0) >= 3,
                $"({done} watered of {dry} dry; each {string.Join("/", Butlers.All.Select(b => b.Count("Water")))})");
        });

        // ---- a following one sent a long way must get there, not be pulled back
        foreach (var (reach, away) in new[] { (1, 13), (2, 28) })
        {
            Vector2 there = default;
            steps.Add(() =>
            {
                while (Butlers.All.Count > 0) Butlers.Remove(Butlers.All[0]);
                foreach (var pair in farm.terrainFeatures.Pairs)
                    if (pair.Value is HoeDirt d) d.state.Value = HoeDirt.watered;
                // a lone dry crop far off, diagonally
                there = Enumerable.Range(0, 6).SelectMany(n => new[] { new Vector2(-away, away - n), new Vector2(-away + n, away), new Vector2(away - n, away), new Vector2(-away, -n) })
                    .Select(o => Me().Tile + o).First(t => farm.isTileOnMap(t) && !farm.terrainFeatures.ContainsKey(t) && !farm.objects.ContainsKey(t));
                Soil(there, seed ?? "472", false);
                var far2 = Butlers.Add();
                far2.Jobs.Remove("Drops");
                far2.Reach = reach;
                Butlers.Save();
                Log($"far crop at {there}, {Vector2.Distance(there, Me().Tile):0} squares off");
            });
            Wait(12);
            steps.Add(() => Expect($"waters it with reach {Butlers.Reaches[reach].Name}", Dirt(there)?.state.Value == HoeDirt.watered && Butlers.All[0].Count("Water") == 1,
                $"(watered {Butlers.All[0].Count("Water")}, butler {Butlers.All[0].Body.Feet / 64f}, task {Butlers.All[0].Task?.Job})"));
            steps.Add(() => farm.terrainFeatures.Remove(there));
        }

        // ---- one stays and works while the farmer is elsewhere
        Vector2 post = default;
        steps.Add(() =>
        {
            while (Butlers.All.Count > 0) Butlers.Remove(Butlers.All[0]);
            var stayer = Butlers.Add();
            stayer.Jobs.Clear();
            stayer.Jobs.Add("Water");
            post = Me().Tile;
            Expect("told to stay", Butlers.StayHere(stayer) == null && stayer.Stays && stayer.Where == "Farm");
            Butlers.Add();
        });
        steps.Add(() => Game1.warpFarmer("Town", 29, 67, 2));
        Wait(3);
        steps.Add(() =>
        {
            foreach (var pair in farm.terrainFeatures.Pairs)
                if (pair.Value is HoeDirt d) d.state.Value = HoeDirt.dry;
            dry = farm.terrainFeatures.Pairs.Count(p => p.Value is HoeDirt { crop: not null } d && d.needsWatering()
                && Math.Abs(p.Key.X - post.X) <= 6 && Math.Abs(p.Key.Y - post.Y) <= 6);
        });
        Wait(30);
        steps.Add(() =>
        {
            var stayer = Butlers.All[0];
            Expect("works on the farm while I'm in town", stayer.Count("Water") > 0 && stayer.Count("Water") >= dry && stayer.Body.Where == "Farm", $"({stayer.Count("Water")} of {dry})");
            Expect("the other one came with me", Butlers.All[1].Body.Where == "Town" && Vector2.Distance(Butlers.All[1].Body.Feet, Me().Position) < 400f);
            Shot("butler-town");
        });
        steps.Add(() =>
        {
            var colour = Butlers.All[0].Colour;
            Butlers.Reset();
            var again = Butlers.All;
            Expect("remembered", again.Count == 2 && again[0].Stays && again[0].Where == "Farm" && again[0].Jobs.SetEquals(new[] { "Water" }) && again[0].Colour == colour);
            Butlers.Follow(again[0]);
            Expect("told to follow again", !again[0].Stays);
        });

        // ---- cost of looking for work: six, every job, the whole farm
        steps.Add(() => Game1.warpFarmer("Farm", 64, 20, 2));
        Wait(3);
        steps.Add(() =>
        {
            while (Butlers.All.Count < 6) Butlers.Add();
            var look = typeof(Butlers).GetMethod("Look", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            var watch = new System.Diagnostics.Stopwatch();
            int looks = 0;
            foreach (var b in Butlers.All)
            {
                b.Reach = 2;
                foreach (var (id, _) in Butlers.Jobs) b.Jobs.Add(id);
                b.Body.Where = Here().NameOrUniqueName;
                for (int i = 0; i < 20; i++)
                {
                    b.Task = null;
                    watch.Start();
                    look.Invoke(Butlers, new object[] { b, Here() });
                    watch.Stop();
                    looks++;
                }
            }
            double ms = watch.Elapsed.TotalMilliseconds / looks;
            Expect("looking for work is cheap", ms < 3, $"{ms:0.000} ms a look; terrain {Here().terrainFeatures.Length}, objects {Here().objects.Length}");
            while (Butlers.All.Count > 3) Butlers.Remove(Butlers.All[^1]);
            Butlers.All[1].Stays = true;
            Butlers.All[1].Where = "Farm";
            Butlers.All[1].X = 60;
            Butlers.All[1].Y = 20;
        });
        steps.Add(() => { Render("butler-menu", AnythingMenu(MagicPage.Butlers)); Game1.keyboardDispatcher.Subscriber = null; });

        // ---- picking who a butler is from the pop-up, and removing them, by clicking the buttons
        const System.Reflection.BindingFlags inside = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
        const System.Reflection.BindingFlags shared = System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic;
        FinderMenu open = null;
        List<(Rectangle Box, Action Click)> Buttons() => (List<(Rectangle, Action)>)typeof(FinderMenu).GetField("_buttons", inside).GetValue(open);
        void Draw(string name) { Render(name, open); Game1.keyboardDispatcher.Subscriber = null; }
        void ClickAt(Rectangle box) => open.receiveLeftClick(box.Center.X, box.Center.Y);
        // the pop-up's cards are the tall buttons, in order
        List<(Rectangle Box, Action Click)> Cards() => Buttons().Where(b => b.Box.Height == 100).ToList();
        steps.Add(() =>
        {
            while (Butlers.All.Count > 0) Butlers.Remove(Butlers.All[0]);
            Critters.Reset();
            open = AnythingMenu(MagicPage.Butlers);
            Draw("pick-0-empty");
            typeof(FinderMenu).GetMethod("OpenPicker", inside).Invoke(open, new object[] { -1, false });
        });
        string[] groups = { "junimos", "farm", "pets", "villagers" };
        var offered = new int[4];
        for (int g = 0; g < 4; g++)
        {
            int group = g;
            steps.Add(() =>
            {
                typeof(FinderMenu).GetField("_pickerGroup", shared).SetValue(null, group);
                typeof(FinderMenu).GetField("_choices", inside).SetValue(open, null);
                Draw("pick-" + (group + 1) + "-" + groups[group]);
                offered[group] = ((System.Collections.ICollection)typeof(FinderMenu).GetField("_choices", inside).GetValue(open)).Count;
                Log($"{groups[group]}: {offered[group]} to pick from");
            });
        }
        // one of each kind, by clicking its card
        foreach (var (group, card, look) in new[] { (0, 0, "Junimo"), (0, 7, "Slime"), (1, 0, "Farm:"), (2, 0, "Cat"), (3, 0, "Villager:") })
        {
            steps.Add(() =>
            {
                typeof(FinderMenu).GetMethod("OpenPicker", inside).Invoke(open, new object[] { -1, false });
                typeof(FinderMenu).GetField("_pickerGroup", shared).SetValue(null, group);
                Draw("pick-open");
                int had = Butlers.All.Count;
                ClickAt(Cards()[card].Box);
                Expect($"pick {look}", Butlers.All.Count == had + 1 && Butlers.All[^1].Look.StartsWith(look), Butlers.All.Count > had ? $"{Butlers.All[^1].Look} {Butlers.NameOf(Butlers.All[^1])}" : "none added");
            });
        }
        steps.Add(() =>
        {
            // change an existing one rather than add
            typeof(FinderMenu).GetMethod("OpenPicker", inside).Invoke(open, new object[] { 0, false });
            typeof(FinderMenu).GetField("_pickerGroup", shared).SetValue(null, 1);
            Draw("pick-change");
            ClickAt(Cards()[1].Box);
            Expect("change who one is", Butlers.All.Count == 5 && Butlers.All[0].Look.StartsWith("Farm:"), Butlers.All[0].Look);
        });
        steps.Add(() =>
        {
            Butlers.Reset();
            Expect("looks are remembered", Butlers.All.Count == 5 && Butlers.All[4].Look.StartsWith("Villager:") && Butlers.All[3].Look == "Cat",
                string.Join(", ", Butlers.All.Select(b => b.Look)));
            typeof(FinderMenu).GetField("_butler", shared).SetValue(null, 0);
            Draw("pick-chips");
            // the X beside the second butler
            var cross = Buttons().Where(b => b.Box.Width == 30 && b.Box.Height == 44).ToList();
            var second = Butlers.All[1];
            ClickAt(cross[1].Box);
            Expect("X removes that one", Butlers.All.Count == 4 && !Butlers.All.Contains(second));
            Draw("pick-chips");
            // the button under the row: wide ones 40 high on the second row, left to right: change, remove, remove all
            var chips = Buttons().Where(b => b.Box.Width == 30 && b.Box.Height == 44).ToList();
            var under = Buttons().Where(b => b.Box.Y == chips[0].Box.Y + 54).OrderBy(b => b.Box.X).ToList();
            var chosen = Butlers.All[0];
            ClickAt(under[1].Box);
            Expect("remove this butler", Butlers.All.Count == 3 && !Butlers.All.Contains(chosen), $"{Butlers.All.Count}");
            Draw("pick-chips");
            under = Buttons().Where(b => b.Box.Y == chips[0].Box.Y + 54).OrderBy(b => b.Box.X).ToList();
            ClickAt(under[2].Box);
            Expect("remove all", Butlers.All.Count == 0 && !Me().modData.ContainsKey("GazzaUK.ValleyFinder/Butlers"));
        });
        // and see them in the world
        steps.Add(() =>
        {
            foreach (var (look, colour) in new[] { ("Slime", 2), ("Farm:White Cow", 0), ("Farm:White Chicken", 0), ("Villager:Abigail", 0), ("Cat", 0), ("Junimo", 3) })
                Butlers.Add(look, colour);
        });
        Wait(3);
        steps.Add(() => Shot("butler-looks"));
        steps.Add(() => { open = AnythingMenu(MagicPage.Butlers); Draw("pick-full"); });
        return steps;
    }

    FinderMenu AnythingMenu(MagicPage page)
    {
        var menu = new FinderMenu(this, Tab.Magic);
        typeof(FinderMenu).GetField("_magicPage", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic).SetValue(null, page);
        return menu;
    }
}
#endif
