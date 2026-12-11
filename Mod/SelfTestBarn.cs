#if SELFTEST
// Developer-only: butlers in barns and coops, and their breaks (VALLEYFINDER_BARN=1 runs only this).
using Microsoft.Xna.Framework;
using StardewValley;
using StardewValley.Buildings;
using StardewValley.Objects;
using SObject = StardewValley.Object;

namespace ValleyFinder;

public partial class ModEntry
{
    List<Action> BarnSteps()
    {
        var steps = new List<Action>();
        void Expect(string name, bool ok, string extra = "") => Log($"{(ok ? "ok  " : "FAIL")} {name} {extra}");
        void Wait(int n) { for (int i = 0; i < n; i++) steps.Add(() => { }); }
        GameLocation farm = null;
        Farmer Me() => Game1.player;
        void Shot(string name)
        {
            using var world = File.Create(Path.Combine(_out, name + ".png"));
            Game1.game1.screen.SaveAsPng(world, Game1.game1.screen.Width, Game1.game1.screen.Height);
        }
        IEnumerable<GameLocation> Homes() => new[] { farm, Utility.getHomeOfFarmer(Me()) }.Concat(farm.buildings.Select(b => b.GetIndoors())).Where(l => l != null).Distinct();
        int InChests(string id) => Homes().SelectMany(l => l.objects.Values.OfType<Chest>()).SelectMany(c => c.GetItemsForPlayer()).Where(i => i?.QualifiedItemId == id).Sum(i => i.Stack);
        var before = new Dictionary<string, int>();
        int Gained(string id) => InChests(id) - before.GetValueOrDefault(id);

        Building barn = null, coop = null;
        AnimalHouse Barn() => (AnimalHouse)barn.GetIndoors();
        AnimalHouse Coop() => (AnimalHouse)coop.GetIndoors();
        long next = 555000111222L;
        FarmAnimal Adopt(AnimalHouse house, string kind, int x, int y)
        {
            var animal = new FarmAnimal(kind, next++, Me().UniqueMultiplayerID);
            house.adoptAnimal(animal);
            animal.age.Value = 40;
            animal.ReloadTextureIfNeeded(true);
            animal.Position = new Vector2(x, y) * 64f;
            return animal;
        }
        FarmAnimal cow = null, sheep = null, hen = null;
        List<Vector2> Troughs(AnimalHouse house)
        {
            var layer = house.map.Layers[0];
            return Enumerable.Range(0, layer.LayerWidth).SelectMany(x => Enumerable.Range(0, layer.LayerHeight).Select(y => new Vector2(x, y)))
                .Where(t => house.doesTileHaveProperty((int)t.X, (int)t.Y, "Trough", "Back") != null).ToList();
        }
        int HayOut(AnimalHouse house) => Troughs(house).Count(t => house.objects.TryGetValue(t, out var o) && o.QualifiedItemId == "(O)178");
        Vector2 Free(GameLocation location, int skip) => Enumerable.Range(2, 12).SelectMany(x => Enumerable.Range(6, 6).Select(y => new Vector2(x, y)))
            .Where(t => location.isTilePlaceable(t) && !location.objects.ContainsKey(t) && location.GetFurnitureAt(t) == null).Skip(skip).First();
        Vector2 egg = default, grabber = default, keg = default;

        steps.Add(() => Game1.warpFarmer("Farm", 64, 20, 2));
        Wait(3);
        steps.Add(() =>
        {
            farm = Game1.currentLocation;
            while (Butlers.All.Count > 0) Butlers.Remove(Butlers.All[0]);
            Vector2 Spot(string type)
            {
                var layer = farm.map.Layers[0];
                return Enumerable.Range(2, layer.LayerWidth - 12).SelectMany(x => Enumerable.Range(8, layer.LayerHeight - 18).Select(y => new Vector2(x, y)))
                    .OrderBy(t => Vector2.Distance(t, Me().Tile)).First(t => Builder.Problem(type, t) == null);
            }
            var at = Spot("Big Barn");
            Expect("barn built", Builder.Build("Big Barn", at) == null);
            barn = farm.getBuildingAt(at);
            at = Spot("Coop");
            Expect("coop built", Builder.Build("Coop", at) == null);
            coop = farm.getBuildingAt(at);
        });
        Wait(1);
        steps.Add(() =>
        {
            cow = Adopt(Barn(), "White Cow", 6, 8);
            sheep = Adopt(Barn(), "Sheep", 9, 9);
            hen = Adopt(Coop(), "White Chicken", 5, 8);
            cow.currentProduce.Value = "184";
            sheep.currentProduce.Value = "440";
            grabber = Free(Barn(), 0);
            var grab = ItemRegistry.Create<SObject>("(BC)165");
            var held = new Chest();
            held.Items.Add(ItemRegistry.Create("(O)186", 2));
            grab.heldObject.Value = held;
            grab.TileLocation = grabber;
            Barn().objects[grabber] = grab;
            keg = Free(Barn(), 3);
            var machine = ItemRegistry.Create<SObject>("(BC)12");
            machine.TileLocation = keg;
            machine.heldObject.Value = ItemRegistry.Create<SObject>("(O)348");
            machine.readyForHarvest.Value = true;
            machine.Location = Barn();
            Barn().objects[keg] = machine;
            egg = Free(Coop(), 2);
            var laid = ItemRegistry.Create<SObject>("(O)176");
            laid.IsSpawnedObject = true;
            laid.TileLocation = egg;
            Coop().objects[egg] = laid;
            Game1.getFarm().piecesOfHay.Value = 40;
            for (int i = 0; i < Me().Items.Count; i++) Me().Items[i] = null;
            var chestAt = Me().Tile + new Vector2(2, 2);
            farm.objects.Remove(chestAt);
            farm.objects[chestAt] = new Chest(true) { TileLocation = chestAt };
            foreach (var id in new[] { "(O)184", "(O)440", "(O)186", "(O)348", "(O)176" }) before[id] = InChests(id);
            Log($"troughs barn={Troughs(Barn()).Count} coop={Troughs(Coop()).Count}; hay out {HayOut(Barn())}/{HayOut(Coop())}");

            var inBarn = Butlers.Add();
            Expect("sent into the barn", Butlers.SendInto(inBarn, barn) == null && inBarn.Stays && inBarn.Where == Barn().NameOrUniqueName);
            // and one told by clicking the coop from outside
            var inCoop = Butlers.Add("Farm:White Chicken");
            Butlers.Choose(inCoop, Butlers.Pointing.Post);
            var door = new Vector2(coop.tileX.Value + 1, coop.tileY.Value + 1);
            Expect("clicking a building sends it inside", Butlers.Point(door) == null && inCoop.Where == Coop().NameOrUniqueName, inCoop.Where);
        });
        Wait(40);
        steps.Add(() =>
        {
            var a = Butlers.All[0];
            Log("barn butler: " + string.Join(", ", a.Done.Select(p => $"{p.Key} {p.Value}")) + "; coop butler: " + string.Join(", ", Butlers.All[1].Done.Select(p => $"{p.Key} {p.Value}")));
            Expect("milks and shears into a chest", cow.currentProduce.Value == null && sheep.currentProduce.Value == null && Gained("(O)184") >= 1 && Gained("(O)440") >= 1, $"milk +{Gained("(O)184")} wool +{Gained("(O)440")}");
            Expect("empties the auto-grabber", Gained("(O)186") == 2, $"+{Gained("(O)186")}");
            Expect("empties a machine in there", Gained("(O)348") == 1, $"+{Gained("(O)348")}");
            Expect("collects eggs", !Coop().objects.ContainsKey(egg) && Gained("(O)176") >= 1, $"+{Gained("(O)176")}");
            Expect("feeds the barn", HayOut(Barn()) == Barn().animalsThatLiveHere.Count, $"{HayOut(Barn())} for {Barn().animalsThatLiveHere.Count}");
            Expect("feeds the coop", HayOut(Coop()) == 1, $"{HayOut(Coop())}");
            Expect("pets them", (cow.wasPet.Value || cow.wasAutoPet.Value) && (hen.wasPet.Value || hen.wasAutoPet.Value));
            Expect("nothing in my backpack", Me().Items.All(i => i == null));
        });

        // ---- the barn doors, from the farm
        steps.Add(() =>
        {
            while (Butlers.All.Count > 0) Butlers.Remove(Butlers.All[0]);
            Customise.SetTime(900);
            barn.animalDoorOpen.Value = false;
            coop.animalDoorOpen.Value = false;
            var doorman = Butlers.Add();
            doorman.Jobs.Clear();
            doorman.Jobs.Add("Doors");
            doorman.Reach = 2;
            Butlers.Save();
            Log($"raining={farm.IsRainingHere()} winter={farm.IsWinterHere()}");
        });
        Wait(14);
        steps.Add(() => Expect("opens the doors on a fine morning", farm.IsRainingHere() || farm.IsWinterHere() || barn.animalDoorOpen.Value && coop.animalDoorOpen.Value, $"barn {barn.animalDoorOpen.Value} coop {coop.animalDoorOpen.Value}"));
        steps.Add(() =>
        {
            Customise.SetTime(1900);
            barn.animalDoorOpen.Value = true;
            coop.animalDoorOpen.Value = true;
            // one cow still out: its door must stay open
            Barn().animals.Remove(cow.myID.Value);
            farm.animals[cow.myID.Value] = cow;
        });
        Wait(14);
        steps.Add(() => Expect("shuts up at night, but not on an animal outside", barn.animalDoorOpen.Value && !coop.animalDoorOpen.Value, $"barn {barn.animalDoorOpen.Value} coop {coop.animalDoorOpen.Value}"));
        steps.Add(() => { farm.animals.Remove(cow.myID.Value); Barn().animals[cow.myID.Value] = cow; });
        Wait(14);
        steps.Add(() => Expect("shuts it once everyone's in", !barn.animalDoorOpen.Value));

        // ---- breaks
        steps.Add(() =>
        {
            while (Butlers.All.Count > 0) Butlers.Remove(Butlers.All[0]);
            Customise.SetTime(1200);
            foreach (var look in new[] { "Farm:White Cow", "Junimo", "Farm:White Chicken", "Villager:Abigail" })
            {
                var b = Butlers.Add(look);
                b.Jobs.Clear();
                Butlers.StayAt(b, Me().Tile + new Vector2(-3 + 2 * (Butlers.All.Count - 1), 2));
            }
            var busy = Butlers.Add("Cat");
            busy.Jobs.Clear();
            busy.NoBreaks = true;
            Butlers.StayAt(busy, Me().Tile + new Vector2(0, -3));
        });
        Wait(16);
        steps.Add(() =>
        {
            Expect("idle butlers take a break", Butlers.All.Take(4).All(b => b.Break != Butlers.Pastime.None), string.Join(", ", Butlers.All.Select(b => $"{b.Look}={b.Break}")));
            Expect("unless told not to", Butlers.All[4].Break == Butlers.Pastime.None);
            var kinds = new[] { Butlers.Pastime.Nap, Butlers.Pastime.Nap, Butlers.Pastime.Music, Butlers.Pastime.Visit };
            for (int i = 0; i < 4; i++)
            {
                var b = Butlers.All[i];
                b.Break = kinds[i];
                b.Left = 5000;
                b.Body.Feet = new Vector2(b.X, b.Y) * 64f + new Vector2(32f, 48f);
                b.Spot = b.Body.Feet;
            }
        });
        Wait(1);
        steps.Add(() => Shot("breaks"));
        steps.Add(() =>
        {
            var dirt = new StardewValley.TerrainFeatures.HoeDirt(0, farm);
            var t = Me().Tile + new Vector2(-3, 3);
            farm.objects.Remove(t);
            farm.terrainFeatures[t] = dirt;
            dirt.crop = new Crop("490", (int)t.X, (int)t.Y, farm);
            var sleeper = Butlers.All[0];
            Butlers.Toggle(sleeper, "Water");
        });
        Wait(6);
        steps.Add(() => Expect("work ends the break", Butlers.All[0].Count("Water") >= 1, $"watered {Butlers.All[0].Count("Water")}, {Butlers.All[0].Break}"));

        // ---- inside the barn, and the choice of building
        steps.Add(() =>
        {
            while (Butlers.All.Count > 0) Butlers.Remove(Butlers.All[0]);
            Butlers.SendInto(Butlers.Add("Slime", 2), barn);
        });
        steps.Add(() => Game1.warpFarmer(Barn().NameOrUniqueName, Barn().warps[0].X, Barn().warps[0].Y - 2, 0));
        Wait(5);
        steps.Add(() => { Expect("seen inside the barn", Butlers.All[0].Body.Where == Game1.currentLocation.NameOrUniqueName); Shot("barn-inside"); });
        steps.Add(() => Game1.warpFarmer("Farm", 64, 20, 2));
        Wait(3);
        const System.Reflection.BindingFlags inside = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
        FinderMenu open = null;
        steps.Add(() =>
        {
            open = AnythingMenu(MagicPage.Butlers);
            Render("barn-menu", open);
            typeof(FinderMenu).GetMethod("OpenPicker", inside).Invoke(open, new object[] { 0, true });
            Render("barn-picker", open);
            var cards = ((List<(Rectangle Box, Action Click)>)typeof(FinderMenu).GetField("_buttons", inside).GetValue(open)).Where(b => b.Box.Height == 130).ToList();
            Log($"buildings to choose from: {cards.Count}");
            Butlers.Follow(Butlers.All[0]);
            open.receiveLeftClick(cards[^1].Box.Center.X, cards[^1].Box.Center.Y);
            Expect("picking a building sends it there", Butlers.All[0].Stays && Game1.getLocationFromName(Butlers.All[0].Where)?.isStructure.Value == true, Butlers.All[0].Where);
            Game1.keyboardDispatcher.Subscriber = null;
        });
        return steps;
    }
}
#endif
