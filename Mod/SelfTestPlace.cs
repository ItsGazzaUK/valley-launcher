#if SELFTEST
// Developer-only: the Place anywhere part of the self-test (VALLEYFINDER_PLACE=1 runs only this).
using Microsoft.Xna.Framework;
using StardewModdingAPI;
using StardewValley;
using StardewValley.Objects;
using StardewValley.TerrainFeatures;

namespace ValleyFinder;

public partial class ModEntry
{
    List<Action> PlaceSteps()
    {
        var steps = new List<Action>();
        var spots = new Dictionary<string, Vector2>();
        void Expect(string name, bool ok, string extra = "") => Log($"{(ok ? "ok  " : "FAIL")} {name} {extra}");
        GameLocation Here() => Game1.currentLocation;
        int Count(string id) => Game1.player.Items.Where(i => i?.QualifiedItemId == id).Sum(i => i.Stack);

        Item Hold(string id, int stack = 1)
        {
            var item = ItemRegistry.Create(id, stack);
            Game1.player.Items[0] = item;
            Game1.player.CurrentToolIndex = 0;
            return item;
        }

        steps.Add(() => Game1.warpFarmer("Town", 29, 67, 2));
        steps.Add(() => { });
        steps.Add(() => { });
        steps.Add(() =>
        {
            Game1.player.Items.Clear();
            while (Game1.player.Items.Count < 12) Game1.player.Items.Add(null);
            var town = Here();
            var all = new List<Vector2>();
            for (int x = 15; x < 55; x++)
                for (int y = 52; y < 85; y++) all.Add(new Vector2(x, y));
            bool Bare(Vector2 t) => !town.objects.ContainsKey(t) && !town.terrainFeatures.ContainsKey(t) && town.furniture.All(f => f.TileLocation != t);
            spots["water"] = Enumerable.Range(0, 120).SelectMany(x => Enumerable.Range(0, 110).Select(y => new Vector2(x, y))).First(t => town.isWaterTile((int)t.X, (int)t.Y) && Bare(t));
            spots["wall"] = all.First(t => town.getTileIndexAt((int)t.X, (int)t.Y, "Buildings") != -1 && !town.isWaterTile((int)t.X, (int)t.Y) && Bare(t));
            var open = all.Where(t => Bare(t) && town.isTilePlaceable(t)).ToList();
            var keys = new[] { "chair", "tv", "rug", "keg", "chest", "fence", "path", "torch", "gem", "hat", "unguarded", "stack" };
            for (int i = 0; i < keys.Length; i++) spots[keys[i]] = open[i * 5];
            Log($"water={spots["water"]} wall={spots["wall"]} open={open.Count}");
            Expect("allowed in town", PlaceAnywhere.AllowedHere(town));
            Placing.Toggle();
            Expect("turned on", Placing.Active);
        });

        void PutAndCheck(string name, string id, string spot, Func<Vector2, bool> there)
        {
            steps.Add(() =>
            {
                Hold(id);
                var tile = spots[spot];
                var gameWould = Utility.playerCanPlaceItemHere(Here(), Game1.player.CurrentItem, (int)tile.X * 64, (int)tile.Y * 64, Game1.player);
                var problem = Placing.Put(tile);
                Expect($"put {name}", problem == null && there(tile) && Count(id) == 0, $"(game alone would allow: {gameWould}; {problem})");
            });
        }

        PutAndCheck("chair on water", "(F)0", "water", t => Here().furniture.Any(f => f.TileLocation == t));
        PutAndCheck("chair on a building", "(F)3", "wall", t => Here().furniture.Any(f => f.TileLocation == t));
        PutAndCheck("TV outdoors", "(F)1466", "tv", t => Here().furniture.Any(f => f.TileLocation == t));
        PutAndCheck("rug", "(F)1628", "rug", t => Here().furniture.Any(f => f.TileLocation == t));
        PutAndCheck("keg", "(BC)12", "keg", t => Here().objects.ContainsKey(t));
        PutAndCheck("chest", "(BC)130", "chest", t => Here().objects.TryGetValue(t, out var o) && o is Chest);
        PutAndCheck("fence", "(O)322", "fence", t => Here().objects.TryGetValue(t, out var o) && o is Fence);
        PutAndCheck("path", "(O)328", "path", t => Here().terrainFeatures.TryGetValue(t, out var f) && f is Flooring);
        PutAndCheck("torch", "(O)93", "torch", t => Here().objects.TryGetValue(t, out var o) && o is Torch);
        PutAndCheck("diamond", "(O)72", "gem", _ => true);
        PutAndCheck("hat", "(H)0", "hat", _ => true);

        steps.Add(() =>
        {
            // five held, one goes down; the same spot can't take a second
            Hold("(O)128", 5);
            var first = Placing.Put(spots["stack"]);
            var again = Placing.Put(spots["stack"]);
            Expect("one from a stack", first == null && again != null && Count("(O)128") == 4, $"({again})");
            Hold("(BC)12");
            Expect("occupied tile refused", Placing.Put(spots["keg"]) != null && Count("(BC)12") == 1);
            Hold("(O)472", 3);
            Expect("seeds left to the game", !PlaceAnywhere.Handles(Game1.player.CurrentItem));
            Hold("(O)287");
            Expect("bombs left to the game", !PlaceAnywhere.Handles(Game1.player.CurrentItem));
            Game1.player.Items[0] = ItemRegistry.Create("(T)Pickaxe");
            Expect("tools left to the game", !PlaceAnywhere.Handles(Game1.player.CurrentItem));
        });

        steps.Add(() =>
        {
            // what a villager walking through does
            var town = Here();
            var tile = spots["keg"];
            town.characterDestroyObjectWithinRectangle(new Rectangle((int)tile.X * 64 + 8, (int)tile.Y * 64 + 8, 32, 32), false);
            Expect("keg survives a villager", town.objects.ContainsKey(tile));
            var loose = spots["unguarded"];
            town.objects.Add(loose, ItemRegistry.Create<StardewValley.Object>("(BC)12"));
            town.characterDestroyObjectWithinRectangle(new Rectangle((int)loose.X * 64 + 8, (int)loose.Y * 64 + 8, 32, 32), false);
            Expect("an unprotected keg is still smashed (control)", !town.objects.ContainsKey(loose));
        });

        steps.Add(() => { Hold("(F)0"); Game1.viewport.X = (int)spots["chair"].X * 64 - Game1.viewport.Width / 2; Game1.viewport.Y = (int)spots["chair"].Y * 64 - Game1.viewport.Height / 2; });
        steps.Add(() => { });
        steps.Add(() =>
        {
            using (var world = File.Create(Path.Combine(_out, "place-town.png")))
                Game1.game1.screen.SaveAsPng(world, Game1.game1.screen.Width, Game1.game1.screen.Height);
            RenderGame("place-hud", false);
            Game1.player.Items[0] = null;
        });

        steps.Add(() =>
        {
            // the click handler: on the ground it acts, over the toolbar it keeps out of the way
            Hold("(O)80");
            var tile = spots["unguarded"];
            var toolbar = Game1.onScreenMenus.OfType<StardewValley.Menus.Toolbar>().First();
            var slot = toolbar.buttons[3].bounds.Center;
            bool over = Placing.Click(SButton.MouseLeft, Config, tile, new Vector2(slot.X, slot.Y));
            Expect("click on the toolbar ignored", !over && Count("(O)80") == 1);
            bool ground = Placing.Click(SButton.MouseLeft, Config, tile, new Vector2(Game1.uiViewport.Width / 2, Game1.uiViewport.Height / 3));
            Expect("click on the ground places", ground && Count("(O)80") == 0);
            Expect("pick that up again", Placing.Take(tile) == null && Count("(O)80") == 1);
            Game1.player.Items[0] = null;
        });

        steps.Add(() =>
        {
            // the town's overnight tidy-up, run twice (this save is on a Sunday, when it clears the most).
            // Called directly, so nothing is written to the save
            int day = Game1.dayOfMonth;
            Here().DayUpdate(day);
            Here().DayUpdate(day);
            var left = new[] { "water", "wall", "tv", "rug" }.Count(k => Here().furniture.Any(f => f.TileLocation == spots[k]));
            var things = new[] { "keg", "chest", "fence", "torch" }.Count(k => Here().objects.ContainsKey(spots[k]));
            Expect("still there after the night", left == 4 && things == 4 && Here().terrainFeatures.ContainsKey(spots["path"]), $"(day {day}: furniture {left}/4, objects {things}/4)");
        });

        void TakeAndCheck(string name, string id, string spot)
        {
            steps.Add(() =>
            {
                Game1.player.Items.Clear();
                while (Game1.player.Items.Count < 12) Game1.player.Items.Add(null);
                var problem = Placing.Take(spots[spot]);
                Expect($"take {name}", problem == null && Count(id) == 1, $"({problem}; got {string.Join(",", Game1.player.Items.Where(i => i != null).Select(i => i.QualifiedItemId))})");
            });
        }

        steps.Add(() =>
        {
            // a chest with something in it must not be picked up
            var chest = (Chest)Here().objects[spots["chest"]];
            chest.Items.Add(ItemRegistry.Create("(O)388", 10));
            Expect("full chest stays", Placing.Take(spots["chest"]) != null && Here().objects.ContainsKey(spots["chest"]));
            chest.Items.Clear();
        });

        TakeAndCheck("chair from water", "(F)0", "water");
        TakeAndCheck("chair from the building", "(F)3", "wall");
        TakeAndCheck("TV", "(F)1466", "tv");
        TakeAndCheck("rug", "(F)1628", "rug");
        TakeAndCheck("keg", "(BC)12", "keg");
        TakeAndCheck("chest", "(BC)130", "chest");
        TakeAndCheck("fence", "(O)322", "fence");
        TakeAndCheck("path", "(O)328", "path");
        TakeAndCheck("torch", "(O)93", "torch");
        TakeAndCheck("diamond", "(O)72", "gem");
        TakeAndCheck("hat", "(H)0", "hat");
        TakeAndCheck("parsnip from the stack", "(O)128", "stack");

        steps.Add(() =>
        {
            Expect("nothing left to take", Placing.Take(spots["gem"]) != null);
            Expect("storage empty", !Game1.player.team.globalInventories.TryGetValue("GazzaUK.ValleyFinder_Decor", out var left) || left.Count == 0);
            // a decoration survives the trip through the save format
            Hold("(O)72");
            Placing.Put(spots["gem"]);
            var storage = Game1.player.team.GetOrCreateGlobalInventory("GazzaUK.ValleyFinder_Decor");
            using var stream = new MemoryStream();
            var serializer = StardewValley.SaveSerialization.SaveSerializer.GetSerializer(typeof(Item));
            serializer.Serialize(stream, storage[0]);
            stream.Position = 0;
            var loaded = (Item)serializer.Deserialize(stream);
            Expect("decoration saves", loaded.QualifiedItemId == "(O)72" && loaded.modData.ContainsKey("GazzaUK.ValleyFinder/At"));
            Placing.Take(spots["gem"]);
        });

        steps.Add(() => Game1.warpFarmer("UndergroundMine3", 6, 6, 2));
        steps.Add(() => { });
        steps.Add(() => { });
        steps.Add(() =>
        {
            Hold("(F)0");
            Expect("blocked in the mines", !PlaceAnywhere.AllowedHere(Here()) && Placing.Put(new Vector2(6, 7)) != null && Count("(F)0") == 1, Here().Name);
        });

        steps.Add(() =>
        {
            Game1.warpFarmer("Farm", 64, 15, 2);
        });
        steps.Add(() => { });
        steps.Add(() => Render("place-abilities", AbilitiesMenu()));
        return steps;
    }

    FinderMenu AbilitiesMenu()
    {
        Config.BoostsEnabled = true;
        var menu = new FinderMenu(this, Tab.Boosts);
        typeof(FinderMenu).GetField("_boostPage", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic)
            ?.SetValue(menu, BoostPage.Abilities);
        return menu;
    }
}
#endif
