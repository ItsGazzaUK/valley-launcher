#if SELFTEST
// Developer-only: the Magic tab part of the self-test (VALLEYFINDER_MAGIC=1 runs only this).
using Microsoft.Xna.Framework;
using StardewValley;
using StardewValley.Characters;
using StardewValley.Monsters;
using StardewValley.TerrainFeatures;

namespace ValleyFinder;

public partial class ModEntry
{
    List<Action> MagicSteps()
    {
        var steps = new List<Action>();
        void Expect(string name, bool ok, string extra = "") => Log($"{(ok ? "ok  " : "FAIL")} {name} {extra}");
        GameLocation Here() => Game1.currentLocation;
        void Wait(int n) { for (int i = 0; i < n; i++) steps.Add(() => { }); }
        int Count(string id) => Game1.player.Items.Where(i => i?.QualifiedItemId == id).Sum(i => i.Stack);
        int Horses() { int n = 0; Utility.ForEachLocation(l => { n += l.characters.Count(c => c is Horse h && h.modData.ContainsKey("GazzaUK.ValleyFinder/Summoned")); return true; }); return n; }
        void Shot(string name)
        {
            using var world = File.Create(Path.Combine(_out, name + ".png"));
            Game1.game1.screen.SaveAsPng(world, Game1.game1.screen.Width, Game1.game1.screen.Height);
        }
        void Empty()
        {
            Game1.player.Items.Clear();
            while (Game1.player.Items.Count < 12) Game1.player.Items.Add(null);
        }

        steps.Add(() => Game1.warpFarmer("Farm", 64, 18, 2));
        Wait(3);
        steps.Add(() =>
        {
            Empty();
            Log("animals: " + string.Join(", ", Critters.All.Select(k => $"{k.Id}={k.Name} {k.Width}x{k.Height}")));
        });

        // ---- riding
        foreach (var (id, shot) in new[] { ("Farm:White Cow", "ride-cow"), ("Farm:Pig", "ride-pig"), ("Farm:White Chicken", "ride-chicken"), ("Slime", "ride-slime"), ("", "ride-horse") })
        {
            steps.Add(() => { Companions.MountKind = id; Expect("hop on " + (id == "" ? "horse" : id), Companions.HopOn() == null); });
            Wait(4);
            steps.Add(() => { Expect("riding", Game1.player.isRidingHorse()); Game1.player.faceDirection(1); });
            Wait(1);
            steps.Add(() => { Shot(shot); Companions.HopOff(); });
            Wait(6);
            steps.Add(() => Expect("got off and the mount left", !Game1.player.isRidingHorse() && Horses() == 0, $"(riding={Game1.player.isRidingHorse()} left={Horses()})"));
        }
        steps.Add(() => { Companions.MountKind = "Farm:White Cow"; Companions.HopOn(); });
        Wait(4);
        steps.Add(() =>
        {
            Expect("riding before the save", Game1.player.isRidingHorse());
            Companions.SendMountsAway();
            Expect("nothing left for the save", !Game1.player.isRidingHorse() && Horses() == 0);
        });

        // ---- pet
        steps.Add(() => { Companions.PetKind = "Farm:White Chicken"; Game1.player.faceDirection(2); });
        Wait(3);
        steps.Add(() => Expect("pet beside me", Companions.Pet.Where == Here().NameOrUniqueName && Vector2.Distance(Companions.Pet.Feet, Game1.player.getStandingPosition()) < 150f,
            $"{Vector2.Distance(Companions.Pet.Feet, Game1.player.getStandingPosition())}"));
        steps.Add(() => Game1.player.Position += new Vector2(320f, 0f));
        Wait(4);
        steps.Add(() => { Expect("pet followed", Vector2.Distance(Companions.Pet.Feet, Game1.player.getStandingPosition()) < 150f); Shot("pet-chicken"); });
        steps.Add(() => Companions.PetKind = "Junimo");
        Wait(2);
        steps.Add(() => Shot("pet-junimo"));
        steps.Add(() => Companions.PetKind = "Slime");
        Wait(2);
        steps.Add(() => Shot("pet-slime"));

        // ---- butler
        var crops = new List<Vector2>();
        steps.Add(() =>
        {
            Companions.PetKind = "Farm:White Chicken";
            var me = Game1.player.Tile;
            foreach (var offset in Enumerable.Range(-5, 11).SelectMany(x => Enumerable.Range(2, 4).Select(y => new Vector2(x, y))))
            {
                var at = me + offset;
                if (crops.Count >= 4 || Here().objects.ContainsKey(at) || Here().terrainFeatures.ContainsKey(at) || !Here().isTilePlaceable(at)) continue;
                var dirt = new HoeDirt(HoeDirt.dry, Here());
                Here().terrainFeatures.Add(at, dirt);
                // made directly, so the save's season doesn't matter
                dirt.crop = new Crop("472", (int)at.X, (int)at.Y, Here());
                dirt.state.Value = HoeDirt.dry;
                if (dirt.crop != null) crops.Add(at);
                else Here().terrainFeatures.Remove(at);
            }
            Log("crops planted: " + crops.Count);
            // far enough away that the farmer's own pull doesn't take them first
            Game1.createItemDebris(ItemRegistry.Create("(O)388", 5), Game1.player.getStandingPosition() + new Vector2(-320f, 0f), -1);
            Game1.createObjectDebris("(O)390", (int)me.X + 5, (int)me.Y, -1, 0, 1f, Here());
            Butlers.All.Clear();
            Butlers.Add().ToBackpack = true;
        });
        void Drops(string when)
        {
            foreach (var d in Here().debris)
                Log($"  {when}: item={d.item?.QualifiedItemId} id={d.itemId.Value} type={d.debrisType.Value} chunks={d.Chunks.Count} at={(d.Chunks.Count > 0 ? d.Chunks[0].position.Value : default)} by={d.DroppedByPlayerID.Value} butler={Butlers.All[0].Body.Feet} me={Game1.player.getStandingPosition()}");
        }
        // the save has crops of its own there too, so give it time to get round them all
        int Dry() => Here().terrainFeatures.Pairs.Count(p => p.Value is HoeDirt { crop: not null } d && d.needsWatering() && d.state.Value == HoeDirt.dry
            && Math.Abs(p.Key.X - Game1.player.Tile.X) <= 6 && Math.Abs(p.Key.Y - Game1.player.Tile.Y) <= 6);
        steps.Add(() => Log($"dry crops within reach: {Dry()}"));
        Wait(60);
        steps.Add(() => Log($"dry crops left: {Dry()}"));
        steps.Add(() => Drops("left over"));
        steps.Add(() =>
        {
            Expect("butler watered the crops", crops.Count > 0 && Dry() == 0 && crops.All(t => ((HoeDirt)Here().terrainFeatures[t]).state.Value == HoeDirt.watered), $"(watered {Butlers.All[0].Count("Water")}, still dry {Dry()})");
            Expect("butler picked up the drops", Count("(O)388") == 5 && Count("(O)390") >= 1, $"(wood {Count("(O)388")} stone {Count("(O)390")} collected {Butlers.All[0].Count("Drops")} left {Here().debris.Count})");
            Shot("butler");
        });

        // ---- made items
        Item relic = null;
        steps.Add(() =>
        {
            Empty();
            var plain = ItemRegistry.Create("(O)74");
            relic = Relics.Create("Gazza's [Star]%", "(O)74", new[] { "Speed", "Magnet", "Luck", "Mighty", "Energy", "Healing", "Glow", "TimeStop" }, "");
            Expect("name kept, codes removed", relic.DisplayName == "Gazza's Star", relic.DisplayName);
            Expect("never stacks with a plain one", !relic.canStackWith(plain) && !plain.canStackWith(relic));
            Log("description: " + relic.getDescription().Replace("\r", "").Replace("\n", " / "));
            Relics.Give(relic);
            Game1.player.Stamina = 10;
        });
        Wait(1);
        string[] Buffs() => new[] { "Speed", "Magnet", "Luck", "Mighty" }.Where(n => Game1.player.buffs.IsApplied("GazzaUK.ValleyFinder_Relic" + n)).ToArray();
        steps.Add(() =>
        {
            Expect("powers on", Buffs().Length == 4 && Game1.player.Stamina == Game1.player.MaxStamina && Game1.currentLightSources.ContainsKey("GazzaUK.ValleyFinder_Glow"),
                $"({string.Join(",", Buffs())} energy {Game1.player.Stamina}/{Game1.player.MaxStamina})");
            using var stream = new MemoryStream();
            var serializer = StardewValley.SaveSerialization.SaveSerializer.GetSerializer(typeof(Item));
            serializer.Serialize(stream, relic);
            stream.Position = 0;
            var loaded = (Item)serializer.Deserialize(stream);
            Expect("made item saves", loaded.DisplayName == "Gazza's Star" && Relics.IsRelic(loaded), loaded.DisplayName);
            Empty();
        });
        Wait(1);
        steps.Add(() => Expect("powers off when it's gone", Buffs().Length == 0 && !Game1.currentLightSources.ContainsKey("GazzaUK.ValleyFinder_Glow")));

        // walking through walls, then losing it while inside one
        var before = Vector2.Zero;
        void Hold(Item item) { Game1.player.Items[0] = item; Game1.player.CurrentToolIndex = 0; }
        steps.Add(() => Relics.Give(Relics.Create("Ghost", "(O)72", new[] { "Ghost" }, "")));
        Wait(1);
        steps.Add(() =>
        {
            before = Game1.player.Position;
            Expect("ghost on", Game1.player.ignoreCollisions);
            var water = Enumerable.Range(0, 80).SelectMany(x => Enumerable.Range(0, 65).Select(y => new Vector2(x, y)))
                .First(t => Here().isWaterTile((int)t.X, (int)t.Y) && Here().isWaterTile((int)t.X + 1, (int)t.Y + 1) && Here().isWaterTile((int)t.X - 1, (int)t.Y - 1));
            Game1.player.Position = water * 64f;
            Log($"stood on water at {water}");
        });
        Wait(1);
        steps.Add(() => Empty());
        Wait(1);
        steps.Add(() => Expect("put back out of the water", !Game1.player.ignoreCollisions && Vector2.Distance(Game1.player.Position, before) < 8f, $"{Game1.player.Position} was {before}"));

        // and the same for a building
        steps.Add(() => Relics.Give(Relics.Create("Ghost", "(O)72", new[] { "Ghost" }, "")));
        Wait(1);
        steps.Add(() =>
        {
            var house = Here().buildings.First(b => b.buildingType.Value == "Farmhouse");
            Game1.player.Position = new Vector2(house.tileX.Value + 4, house.tileY.Value + 1) * 64f;
        });
        Wait(1);
        steps.Add(() => Empty());
        Wait(1);
        steps.Add(() => Expect("put back out of the house", Vector2.Distance(Game1.player.Position, before) < 8f, $"{Game1.player.Position} was {before}"));
        // standing somewhere ordinary must not be mistaken for being inside something
        steps.Add(() =>
        {
            Hold(Relics.Create("Blinker", "(O)64", Array.Empty<string>(), "Blink"));
            var open = Game1.player.Tile + new Vector2(0f, 2f);
            Relics.Use(open);
            Expect("blink to open ground", Vector2.Distance(Game1.player.Tile, open) < 1.1f, $"{Game1.player.Tile} -> {open}");
            Empty();
        });

        // click powers
        steps.Add(() =>
        {
            Hold(Relics.Create("Blinker", "(O)64", Array.Empty<string>(), "Blink"));
            var target = Game1.player.Tile + new Vector2(-4f, 0f);
            Expect("blink", Relics.Use(target) && Vector2.Distance(Game1.player.Tile, target) < 1.1f, $"{Game1.player.Tile} -> {target}");
        });
        Wait(1);
        steps.Add(() =>
        {
            Hold(Relics.Create("Grower", "(O)60", Array.Empty<string>(), "Grow"));
            Relics.Use(crops[0]);
            Expect("instant grow", ((HoeDirt)Here().terrainFeatures[crops[0]]).crop.fullyGrown.Value || ((HoeDirt)Here().terrainFeatures[crops[0]]).readyForHarvest());
        });
        Wait(1);
        Monster slime = null;
        steps.Add(() =>
        {
            var tile = Game1.player.Tile + new Vector2(5f, 3f);
            slime = new GreenSlime(tile * 64f, 0);
            Here().characters.Add(slime);
            Hold(Relics.Create("Zapper", "(O)62", Array.Empty<string>(), "Lightning"));
            int health = slime.Health;
            Relics.Use(tile);
            Expect("lightning hits monsters", slime.Health < health || !Here().characters.Contains(slime), $"({health} -> {slime.Health})");
            Expect("lightning spares crops", Here().terrainFeatures.ContainsKey(crops[1]));
            Shot("lightning");
        });
        Wait(1);
        steps.Add(() =>
        {
            Here().characters.Remove(slime);
            Hold(Relics.Create("Party", "(O)84", Array.Empty<string>(), "Fireworks"));
            Expect("fireworks", Relics.Use(Game1.player.Tile + new Vector2(0f, -2f)));
            Hold(ItemRegistry.Create("(O)74"));
            Expect("ordinary items have no click power", !Relics.Use(Game1.player.Tile));
        });

        // ---- every animal, facing down, right, up and left
        steps.Add(() =>
        {
            var device = Game1.graphics.GraphicsDevice;
            var kinds = Critters.All;
            const int cell = 140, perRow = 4;
            int groups = (kinds.Count + 2) / 3;
            using var target = new Microsoft.Xna.Framework.Graphics.RenderTarget2D(device, cell * perRow * 3 + 40, cell * groups);
            using var batch = new Microsoft.Xna.Framework.Graphics.SpriteBatch(device);
            var previous = device.GetRenderTargets();
            device.SetRenderTarget(target);
            device.Clear(new Color(120, 150, 90));
            batch.Begin(Microsoft.Xna.Framework.Graphics.SpriteSortMode.FrontToBack, Microsoft.Xna.Framework.Graphics.BlendState.AlphaBlend, Microsoft.Xna.Framework.Graphics.SamplerState.PointClamp);
            for (int i = 0; i < kinds.Count; i++)
                for (int turn = 0; turn < 4; turn++)
                {
                    var at = new Vector2(Game1.viewport.X + (i % 3) * (cell * perRow + 20) + turn * cell + cell / 2, Game1.viewport.Y + (i / 3) * cell + cell - 12);
                    Critters.Draw(batch, kinds[i], at, new[] { 2, 1, 0, 3 }[turn], false, 1f, 0.5f);
                }
            batch.End();
            device.SetRenderTargets(previous);
            using var file = File.Create(Path.Combine(_out, "animals.png"));
            target.SaveAsPng(file, target.Width, target.Height);
        });

        // ---- the menu
        foreach (var (page, shot) in new[] { (MagicPage.Items, "menu-items"), (MagicPage.Ride, "menu-ride"), (MagicPage.Pets, "menu-pets") })
            steps.Add(() =>
            {
                var menu = new FinderMenu(this, Tab.Magic);
                typeof(FinderMenu).GetField("_magicPage", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic).SetValue(null, page);
                Render(shot, menu);
            });
        steps.Add(() => { Companions.PetKind = ""; Butlers.Remove(Butlers.All[0]); });
        return steps;
    }
}
#endif
