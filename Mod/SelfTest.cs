#if SELFTEST
// Developer-only: compiled with -p:SelfTest=true. Loads a save (never sleeps, so nothing is written),
// exercises every feature, saves pictures of each screen, then quits.
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using StardewModdingAPI;
using StardewModdingAPI.Events;
using StardewValley;
using StardewValley.Menus;

namespace ValleyFinder;

public partial class ModEntry
{
    string _out, _save;
    int _ticks, _stage, _step;
    readonly List<string> _report = new();
    List<Action> _steps;

    partial void SetupSelfTest()
    {
        _out = Environment.GetEnvironmentVariable("VALLEYFINDER_TEST");
        _save = Environment.GetEnvironmentVariable("VALLEYFINDER_SAVE");
        if (string.IsNullOrEmpty(_out) || string.IsNullOrEmpty(_save)) return;
        Directory.CreateDirectory(_out);
        // never the player's real pictures
        Pictures.Use(Path.Combine(_out, "pictures"));
        Pictures.WaitForLoads = Environment.GetEnvironmentVariable("VALLEYFINDER_PERF") != "1";
        Helper.Events.GameLoop.UpdateTicked += SelfTestTick;
    }

    void Log(string line)
    {
        _report.Add(line);
        File.WriteAllLines(Path.Combine(_out, "report.txt"), _report);
    }

    void Check(string name, Action action)
    {
        try { action(); }
        catch (Exception ex) { Log($"FAIL {name}: {ex}"); }
    }

    void SelfTestTick(object sender, UpdateTickedEventArgs e)
    {
        _ticks++;
        if (_ticks > 60 * 240) { Log("TIMEOUT stage " + _stage); Game1.game1.Exit(); return; }
        switch (_stage)
        {
            case 0:
                if (_ticks > 240 && Game1.activeClickableMenu is TitleMenu)
                {
                    SaveGame.Load(_save);
                    Game1.exitActiveMenu();
                    _stage = 1;
                    _ticks = 0;
                }
                break;
            case 1:
                if (!Context.IsWorldReady || _ticks < 300) return;
                Game1.options.pauseWhenOutOfFocus = false;
                _steps = Environment.GetEnvironmentVariable("VALLEYFINDER_WHEEL") == "1" ? WheelSteps()
                    : Environment.GetEnvironmentVariable("VALLEYFINDER_BARN") == "1" ? BarnSteps()
                    : Environment.GetEnvironmentVariable("VALLEYFINDER_BUTLER") == "1" ? ButlerSteps()
                    : Environment.GetEnvironmentVariable("VALLEYFINDER_TIME") == "1" ? TimeSteps()
                    : Environment.GetEnvironmentVariable("VALLEYFINDER_DROP") == "1" ? DropSteps()
                    : Environment.GetEnvironmentVariable("VALLEYFINDER_ANY") == "1" ? AnythingSteps()
                    : Environment.GetEnvironmentVariable("VALLEYFINDER_CUSTOM") == "1" ? CustomSteps()
                    : Environment.GetEnvironmentVariable("VALLEYFINDER_MAGIC") == "1" ? MagicSteps()
                    : Environment.GetEnvironmentVariable("VALLEYFINDER_PLACE") == "1" ? PlaceSteps()
                    : Environment.GetEnvironmentVariable("VALLEYFINDER_PERF") == "1" ? PerfSteps() : Steps();
                _stage = 2;
                _ticks = 0;
                break;
            case 2:
                if (_ticks < 45) return;
                _ticks = 0;
                if (_step >= _steps.Count) { Log("DONE"); _stage = 3; Game1.game1.Exit(); return; }
                var index = _step++;
                Check("step " + index, _steps[index]);
                break;
        }
    }

    List<Action> Steps()
    {
        var steps = new List<Action>();

        steps.Add(() =>
        {
            Log($"location={Game1.currentLocation.NameOrUniqueName} locked={Locked} twitch={Twitch.Status}");
            var frame = new Color[1];
            Game1.menuTexture.GetData(0, new Rectangle(30, 262, 1, 1), frame, 0, 1);
            Log($"saved menu colour='{Config.GameMenuColour}' frame pixel at start={Theme.Hex(frame[0])}");
            Check("parse", () =>
            {
                var c = TwitchClient.Parse("@badges=moderator/1;display-name=Bob :bob!bob@bob.tmi.twitch.tv PRIVMSG #x :!where  Abigail");
                Log($"parse: {c.User}|{c.Word}|{c.Argument}|{c.IsPrivileged}");
                Log($"parse non-command: {TwitchClient.Parse(":a!a@a PRIVMSG #x :hello") == null}");
                Log($"channel: '{TwitchClient.CleanChannel("https://www.twitch.tv/Some_One?x=1")}' '{TwitchClient.CleanChannel("bad name")}'");
            });
            // the real unlock path: an anonymous, read-only join of a public channel
            Config.TwitchChannel = "";
            Twitch.Start("twitchdev");
        });
        steps.Add(() => Render("01-locked-twitch", new FinderMenu(this)));
        for (int i = 0; i < 6; i++) steps.Add(() => { });
        steps.Add(() =>
        {
            Log($"after connect: connected={Twitch.Connected} locked={Locked} status={Twitch.Status}");
            Render("02-twitch", new FinderMenu(this, Tab.Twitch));
            Twitch.Stop();
            _connectedThisSession = true; // keep testing even with no internet
        });

        steps.Add(() =>
        {
            void Dump(string name, Func<List<Hit>> search)
            {
                Check(name, () =>
                {
                    var watch = System.Diagnostics.Stopwatch.StartNew();
                    var hits = search();
                    Log($"{name}: {hits.Count} hits in {watch.ElapsedMilliseconds}ms: " + string.Join(" | ", hits.Take(5).Select(h => $"{h.Title} [{h.Sub}]")));
                    foreach (var h in hits.Take(3)) h.Details?.Invoke();
                });
            }
            Dump("people", () => Finder.People(""));
            Dump("people abig", () => Finder.People("abig"));
            Dump("items", () => Finder.Items(""));
            Dump("ready", () => Finder.Ready(""));
            Dump("places", () => Finder.Places(""));
            Dump("guide", () => Guide.Search(""));
            foreach (var name in new[] { "Parsnip", "Pufferfish", "Mayonnaise", "Salad", "Wood", "Lobster", "Apple", "Coffee", "Keg" })
                Check("sources " + name, () =>
                {
                    var hit = Guide.Search(name, 1).First();
                    Log($"get {hit.Title}: " + string.Join(" // ", Guide.Sources(hit.ItemId)));
                });
            Check("today", () => Log("today: " + string.Join(" // ", Finder.TodayLines())));
            foreach (var (word, arg) in new[] { ("where", "abigail"), ("where", "pierre"), ("where", "axe"), ("where", "town"), ("where", "pufferfish"),
                         ("where", "zzzz"), ("gift", "sam"), ("birthday", ""), ("today", ""), ("track", "linus"), ("get", "diamond") })
                Check("chat " + word, () => Log($"!{word} {arg} -> {_chat.Answer(new ChatCommand("tester", word, arg, true))}"));
            Log($"viewer !track with Mods only -> {_chat.Answer(new ChatCommand("viewer", "track", "linus", false)) ?? "(ignored)"}");
        });

        steps.Add(() =>
        {
            var routes = new List<string>();
            var missing = new List<string>();
            var watch = System.Diagnostics.Stopwatch.StartNew();
            foreach (var person in Finder.People(""))
            {
                Tracker.Track(person);
                if (!Tracker.Active) continue;
                (Tracker.PointAt == null ? missing : routes).Add(Tracker.Label);
                Tracker.Stop();
            }
            Log($"routes from {Game1.currentLocation.Name}: {routes.Count} ok, {missing.Count} none, {watch.ElapsedMilliseconds}ms");
            foreach (var r in routes.Take(6)) Log("  " + r);
            foreach (var r in missing) Log("  NO ROUTE: " + r);
            foreach (var name in new[] { "Mine", "Sewer", "Desert", "CommunityCenter", "Saloon", "Forest", "Mountain" })
            {
                var place = Finder.Places("").FirstOrDefault(h => h.Location.Name == name);
                if (place == null) continue;
                Tracker.Track(place);
                Log($"  to {name}: {Tracker.Label} @ {Tracker.PointAt}");
                Tracker.Stop();
            }
        });

        steps.Add(() => Game1.warpFarmer("Town", 29, 67, 2));
        steps.Add(() => { });
        steps.Add(() => { });
        steps.Add(() =>
        {
            int ok = 0, none = 0;
            foreach (var person in Finder.People(""))
            {
                Tracker.Track(person);
                if (!Tracker.Active) continue;
                if (Tracker.PointAt == null) { none++; Log("  NO ROUTE: " + Tracker.Label); } else ok++;
                Tracker.Stop();
            }
            Log($"routes from {Game1.currentLocation.Name}: {ok} ok, {none} none");
            foreach (var name in new[] { "Mine", "Sewer", "Desert", "SeedShop", "FarmHouse" })
            {
                var place = Finder.Places("").FirstOrDefault(h => h.Location.Name == name);
                if (place == null) continue;
                Tracker.Track(place);
                Log($"  to {name}: {Tracker.Label} @ {Tracker.PointAt}");
                Tracker.Stop();
            }
            Log("!where town -> " + _chat.Answer(new ChatCommand("t", "where", "town", true)));
            Log("!get diamond -> " + _chat.Answer(new ChatCommand("t", "get", "diamond", true)));
            Log("!get salad -> " + _chat.Answer(new ChatCommand("t", "get", "salad", true)));
            Log("guide first: " + string.Join(", ", Guide.Search("", 4).Select(h => h.Title)));
        });

        FinderMenu typed = null;
        steps.Add(() =>
        {
            typed = new FinderMenu(this, Tab.People);
            typed.SetQuery("");
            Game1.activeClickableMenu = typed;
        });
        steps.Add(() => { foreach (var c in "ell") Game1.keyboardDispatcher.Subscriber.RecieveTextInput(c); typed.receiveKeyPress(Microsoft.Xna.Framework.Input.Keys.E); });
        steps.Add(() => Log($"typed 'ell': menu still open={Game1.activeClickableMenu == typed}"));
        steps.Add(() => Render("13-typed", typed));
        steps.Add(() =>
        {
            // the big button sits at the bottom of the right-hand pane
            var window = new Rectangle(typed.xPositionOnScreen, typed.yPositionOnScreen, typed.width, typed.height);
            typed.receiveLeftClick(window.Right - 200, window.Bottom - 55);
            Log($"clicked SHOW ME THE WAY: tracking={Tracker.Active} label={Tracker.Label} menuClosed={Game1.activeClickableMenu == null}");
            Tracker.Stop();
        });

        FinderMenu menu = null;
        void Show(string name, Tab tab, string query)
        {
            steps.Add(() =>
            {
                menu = new FinderMenu(this, tab);
                menu.SetQuery(query);
                Game1.activeClickableMenu = menu; // let the real game draw it for a while too
            });
            steps.Add(() => { Render(name, menu); menu.exitThisMenu(false); });
        }
        Show("03-people", Tab.People, "");
        Show("04-items", Tab.Items, "");
        Show("05-ready", Tab.Ready, "");
        Show("06-places", Tab.Places, "");
        Show("07-howto", Tab.HowTo, "pufferfish");
        Show("08-today", Tab.Today, "");
        Show("09-colours", Tab.Colours, "");
        steps.Add(() => UsePreset("Rose Pink"));
        Show("10-people-pink", Tab.People, "a");
        steps.Add(() => { SetColour(0, new Color(10, 40, 40)); SetColour(1, new Color(255, 190, 40)); SetColour(2, Color.White); });
        Show("11-custom", Tab.Colours, "");

        // ---- pictures
        void Frame(string name)
        {
            using (var world = File.Create(Path.Combine(_out, name + "-world.png")))
                Game1.game1.screen.SaveAsPng(world, Game1.game1.screen.Width, Game1.game1.screen.Height);
            Log("captured " + name);
        }
        steps.Add(() =>
        {
            Log("pictures: " + string.Join(", ", Pictures.Files()));
            foreach (var file in Pictures.Files())
            {
                var watch = System.Diagnostics.Stopwatch.StartNew();
                var picture = Pictures.Get(file);
                if (picture == null) { Log($"  {file}: could not open (expected for the broken one)"); continue; }
                var distinct = picture.Frames.Select(f => { var d = new Color[f.Width * f.Height]; f.GetData(d); uint h = 17; foreach (var c in d) h = unchecked(h * 31 + c.PackedValue); return h; }).Distinct().Count();
                Log($"  {file}: {picture.Width}x{picture.Height} frames={picture.Frames.Length} different={distinct} loop={picture.Total}ms load={watch.ElapsedMilliseconds}ms thumb={Pictures.Thumb(file)?.Width}");
            }
            Log($"outside the folder refused: {Pictures.Get("..\\report.txt") == null}");
        });
        Show("30-pictures-tab", Tab.Pictures, "");
        steps.Add(() =>
        {
            var place = new PlaceMenu(this, "badge.png", true);
            Game1.activeClickableMenu = place;
            place.receiveScrollWheelAction(1);
            place.receiveScrollWheelAction(1);
            Render2("31-placing", place);
            place.Drop();
            Log($"screen placing: count={Pictures.Screen.Count} size={Pictures.Screen[0].Size:0} closed={Game1.activeClickableMenu == null}");
            Pictures.Screen[0].X = 0.12f; Pictures.Screen[0].Y = 0.2f;
            var world = new PlaceMenu(this, "owner.gif", false);
            Game1.activeClickableMenu = world;
            world.receiveRightClick(0, 0);
            Log($"cancel leaves nothing: world={Pictures.World.Count} closed={Game1.activeClickableMenu == null}");
            var me = Game1.player.getStandingPosition();
            Pictures.Add(new Placed { File = "owner.gif", Location = Game1.currentLocation.NameOrUniqueName, X = me.X - 128, Y = me.Y - 32, Size = 3 });
            // in front of the farmer, to show the depth order
            Pictures.Add(new Placed { File = "badge.png", Location = Game1.currentLocation.NameOrUniqueName, X = me.X + 16, Y = me.Y + 40, Size = 1.5f, Opacity = 0.75f });
        });
        steps.Add(() => Frame("32-indoors"));
        steps.Add(() => RenderGame("33-screen-sticker", false));
        steps.Add(() =>
        {
            var first = Pictures.World.Count + Pictures.Screen.Count;
            Pictures.Use(Pictures.Folder);
            Log($"reloaded from disk: {Pictures.World.Count + Pictures.Screen.Count} of {first}, here={Pictures.Here().Count()}");
        });
        steps.Add(() => { var m = new FinderMenu(this, Tab.Pictures); Game1.activeClickableMenu = m; });
        steps.Add(() =>
        {
            var m = (FinderMenu)Game1.activeClickableMenu;
            var window = new Rectangle(m.xPositionOnScreen, m.yPositionOnScreen, m.width, m.height);
            Render("34-pictures-tab", m);
            m.receiveLeftClick(window.Right - 200, window.Y + 140); // the "Placed here" button
        });
        steps.Add(() => { var m = (FinderMenu)Game1.activeClickableMenu; Render("35-placed", m); m.exitThisMenu(false); });
        steps.Add(() =>
        {
            foreach (var item in Pictures.Here().ToList()) Pictures.Remove(item);
            Log($"removed all: {Pictures.Here().Count()}");
        });
        // a big picture reaching below the farmer's feet: flat, the farmer is on top; standing, it covers them
        steps.Add(() =>
        {
            var me = Game1.player.getStandingPosition();
            Pictures.Add(new Placed { File = "badge.png", Location = Game1.currentLocation.NameOrUniqueName, X = me.X, Y = me.Y + 96, Size = 4 });
        });
        steps.Add(() => Frame("36-flat"));
        steps.Add(() => { foreach (var item in Pictures.World) item.Standing = true; });
        steps.Add(() => Frame("37-standing"));
        steps.Add(() => { var m = new FinderMenu(this, Tab.Pictures); Game1.activeClickableMenu = m; });
        steps.Add(() =>
        {
            var m = (FinderMenu)Game1.activeClickableMenu;
            m.receiveLeftClick(m.xPositionOnScreen + m.width - 200, m.yPositionOnScreen + 140); // "Placed here"
        });
        steps.Add(() =>
        {
            var m = (FinderMenu)Game1.activeClickableMenu;
            Render("38-placed", m);
            // the new button is the leftmost of the four in the first row
            m.receiveLeftClick(m.xPositionOnScreen + m.width - 28 - 624 + 90, m.yPositionOnScreen + 196);
            Log($"layer button: standing={Pictures.World[0].Standing}");
            m.exitThisMenu(false);
        });
        steps.Add(() => { foreach (var item in Pictures.Here().ToList()) Pictures.Remove(item); });

        // ---- boosts (the save is never written: the test doesn't sleep)
        void Page(string name, BoostPage page)
        {
            steps.Add(() =>
            {
                var m = new FinderMenu(this, Tab.Boosts);
                Game1.activeClickableMenu = m;
            });
            steps.Add(() =>
            {
                var m = (FinderMenu)Game1.activeClickableMenu;
                int each = (m.width - 40 - 38) / 6;
                m.receiveLeftClick(m.xPositionOnScreen + 24 + (int)page * (each + 6) + each / 2, m.yPositionOnScreen + 140);
            });
            steps.Add(() => { var m = (FinderMenu)Game1.activeClickableMenu; Render(name, m); m.exitThisMenu(false); });
        }
        steps.Add(() =>
        {
            var me = Game1.player;
            Config.BoostsEnabled = false;
            Config.EndlessEnergy = true;
            me.Stamina = 10;
            Boosts.Update();
            Log($"boosts off changes nothing: stamina={me.Stamina}");
            Config.BoostsEnabled = true;
            Boosts.Update();
            Log($"endless energy: {me.Stamina}/{me.MaxStamina}");
            Config.EndlessEnergy = false;
            int energy = me.MaxStamina, health = me.maxHealth;
            Boosts.MoreEnergy(); Boosts.MoreEnergy(); Boosts.MoreHealth();
            Log($"energy {energy}->{me.MaxStamina} health {health}->{me.maxHealth}");
            for (int i = 0; i < 20; i++) { Boosts.MoreEnergy(); Boosts.MoreHealth(); }
            Log($"limits: +{Boosts.AddedEnergy} +{Boosts.AddedHealth}");
            Boosts.UndoExtra();
            Log($"undo restores exactly: {me.MaxStamina == energy && me.maxHealth == health}");

            int space = me.MaxItems;
            while (Boosts.BiggerBackpack()) { }
            Log($"backpack {space}->{me.MaxItems} slots={me.Items.Count}");

            int bagsBefore = me.team.globalInventories.Count();
            Finder.Items("");
            Log($"searching creates no bags: {me.team.globalInventories.Count() == bagsBefore}");
            int money = me.Money;
            Boosts.AddMoney(10000);
            Log($"money +{me.Money - money}");
            Log($"watered {Boosts.WaterCrops()} then {Boosts.WaterCrops()}; petted {Boosts.PetAnimals()} then {Boosts.PetAnimals()}");
        });
        steps.Add(() => Boosts.OpenBag(1));
        steps.Add(() =>
        {
            var bag = Game1.activeClickableMenu as ItemGrabMenu;
            Log($"bag opens: {bag != null}");
            if (bag == null) return;
            // click the first thing in the backpack to move it into the bag, then click it back
            var mine = Game1.player.Items.First(i => i != null);
            string name = mine.Name;
            var slot = bag.inventory.inventory[Game1.player.Items.IndexOf(mine)].bounds.Center;
            bag.receiveLeftClick(slot.X, slot.Y);
            Log($"put '{name}' in: bag holds {Boosts.BagCount(1)} backpack has it={Game1.player.Items.Any(i => i?.Name == name)}");
            bag = (ItemGrabMenu)Game1.activeClickableMenu;
            RenderGame("40-bag", true);
            Log("found in search: " + string.Join(" | ", Finder.Items(name).Where(h => h.Sub.StartsWith("Extra bag")).Select(h => h.Title + " [" + h.Sub + "]")));
            var inside = bag.ItemsToGrabMenu.inventory[0].bounds.Center;
            bag.receiveLeftClick(inside.X, inside.Y);
            Log($"took it back: bag holds {Boosts.BagCount(1)} backpack has it={Game1.player.Items.Any(i => i?.Name == name)}");
            Game1.activeClickableMenu.exitThisMenu(false);
        });
        steps.Add(() =>
        {
            for (int skill = 0; skill < 5; skill++)
            {
                int before = Boosts.SkillLevel(skill);
                bool up = Boosts.LevelUp(skill);
                Log($"{Boosts.SkillNames[skill]}: {before}->{Boosts.SkillLevel(skill)} ({up})");
            }
            while (Boosts.LevelUp(0)) { }
            Log($"max farming={Boosts.SkillLevel(0)} level-up screens waiting={Game1.player.newLevels.Count}");
        });
        float speed = 0;
        steps.Add(() =>
        {
            speed = Game1.player.getMovementSpeed();
            Config.FastFeet = Config.BigMagnet = Config.LuckyCharm = Config.Fighter = Config.FreezeTime = true;
        });
        steps.Add(() => Log($"abilities: speed {speed:0.0}->{Game1.player.getMovementSpeed():0.0} magnet={Game1.player.GetAppliedMagneticRadius()} luck={Game1.player.LuckLevel} hit=+{Game1.player.buffs.AttackMultiplier:0.0} defence={Game1.player.buffs.Defense} time={Game1.timeOfDay} interval={Game1.gameTimeInterval} timePasses={Game1.shouldTimePass()}"));
        steps.Add(() => Config.FastFeet = Config.BigMagnet = Config.LuckyCharm = Config.Fighter = Config.FreezeTime = false);
        steps.Add(() => Log($"abilities off: speed={Game1.player.getMovementSpeed():0.0} magnet={Game1.player.GetAppliedMagneticRadius()} luck={Game1.player.LuckLevel} interval={Game1.gameTimeInterval} timePasses={Game1.shouldTimePass()} hit=+{Game1.player.buffs.AttackMultiplier:0.0} defence={Game1.player.buffs.Defense}"));
        steps.Add(() => { });
        steps.Add(() => Log($"later: time={Game1.timeOfDay} interval={Game1.gameTimeInterval} active={Game1.game1.IsActive} animals={Finder.Locations().Sum(l => l.animals.Count())}"));
        // money typed in, and the spawner searched and used through the menu
        steps.Add(() => Game1.activeClickableMenu = new FinderMenu(this, Tab.Boosts));
        void ClickPage(BoostPage page)
        {
            var m = (FinderMenu)Game1.activeClickableMenu;
            int each = (m.width - 40 - 38) / 6;
            m.receiveLeftClick(m.xPositionOnScreen + 24 + (int)page * (each + 6) + each / 2, m.yPositionOnScreen + 140);
        }
        void Type(string text) { foreach (var c in text) Game1.keyboardDispatcher.Subscriber.RecieveTextInput(c); }
        steps.Add(() =>
        {
            var m = (FinderMenu)Game1.activeClickableMenu;
            ClickPage(BoostPage.Money);
            int before = Game1.player.Money;
            Type("12x3 45");
            m.receiveKeyPress(Microsoft.Xna.Framework.Input.Keys.Enter);
            Log($"typed money (digits only): +{Game1.player.Money - before}");
            Boosts.AddMoney(int.MaxValue);
            Log($"money ceiling: {Game1.player.Money}");
            Boosts.AddMoney(-int.MaxValue);
            Log($"money floor: {Game1.player.Money}");
        });
        steps.Add(() => { var m = (FinderMenu)Game1.activeClickableMenu; Render("46-money", m); ClickPage(BoostPage.Spawner); Type("diamond"); });
        steps.Add(() =>
        {
            var m = (FinderMenu)Game1.activeClickableMenu;
            int had = Game1.player.Items.CountId("(O)72");
            m.receiveKeyPress(Microsoft.Xna.Framework.Input.Keys.Enter);
            Log($"spawn from menu: diamonds {had}->{Game1.player.Items.CountId("(O)72")} menuOpen={Game1.activeClickableMenu == m}");
            Render("47-spawner", m);
            m.exitThisMenu(false);
        });
        steps.Add(() =>
        {
            foreach (var name in new[] { "Stone", "Wood", "Parsnip", "Galaxy Sword", "Keg", "Prismatic Shard" })
            {
                var entry = Spawner.Search(name).First();
                Log($"spawn {name}: {entry.Id} {entry.Kind} quality={entry.HasQuality} -> {Spawner.Give(entry, name == "Galaxy Sword" ? 999 : 5, 4)}");
            }
            // everything in the list must be creatable
            var bad = new List<string>();
            var all = Spawner.Search("");
            foreach (var entry in all)
                try { if (ItemRegistry.Create(entry.Id, 1, 0, allowNull: true) == null) bad.Add(entry.Id); }
                catch (Exception ex) { bad.Add(entry.Id + " " + ex.GetType().Name); }
            Log($"spawner lists {all.Count} items; can't be made: {bad.Count} {string.Join(", ", bad.Take(8))}");
        });
        Page("41-boost-body", BoostPage.Body);
        Page("42-boost-backpack", BoostPage.Backpack);
        Page("43-boost-skills", BoostPage.Skills);
        Page("44-boost-abilities", BoostPage.Abilities);
        steps.Add(() => { Boosts.GoHome(); });
        steps.Add(() => { });
        steps.Add(() => Log("home: " + Game1.currentLocation.NameOrUniqueName));

        // ---- adding a picture from elsewhere on the PC (a test folder stands in)
        steps.Add(() =>
        {
            var outside = Path.Combine(_out, "elsewhere");
            Directory.CreateDirectory(outside);
            File.Copy(Path.Combine(Pictures.Folder, "badge.png"), Path.Combine(outside, "badge.png"), true);
            File.Copy(Path.Combine(Pictures.Folder, "owner.gif"), Path.Combine(outside, "new one.gif"), true);
            File.WriteAllText(Path.Combine(outside, "notes.txt"), "x");
            Log($"add: same={Pictures.Import(Path.Combine(outside, "badge.png"))} new={Pictures.Import(Path.Combine(outside, "new one.gif"))} text={Pictures.Import(Path.Combine(outside, "notes.txt")) ?? "(refused)"}");
        });
        steps.Add(() => { var m = new FinderMenu(this, Tab.Pictures); Game1.activeClickableMenu = m; });
        steps.Add(() =>
        {
            var m = (FinderMenu)Game1.activeClickableMenu;
            m.receiveLeftClick(m.xPositionOnScreen + m.width / 2, m.yPositionOnScreen + 140); // "Add from my PC"
        });
        steps.Add(() => { var m = (FinderMenu)Game1.activeClickableMenu; Render("45-add-warning", m); m.exitThisMenu(false); });

        uint original = 0;
        uint Fingerprint()
        {
            var data = new Color[Game1.mouseCursors.Width * Game1.mouseCursors.Height];
            Game1.mouseCursors.GetData(data);
            var menu = new Color[Game1.menuTexture.Width * Game1.menuTexture.Height];
            Game1.menuTexture.GetData(menu);
            var newer = new Color[Game1.mouseCursors_1_6.Width * Game1.mouseCursors_1_6.Height];
            Game1.mouseCursors_1_6.GetData(newer);
            uint hash = 17;
            foreach (var c in data.Concat(menu).Concat(newer)) hash = unchecked(hash * 31 + c.PackedValue);
            return hash;
        }
        void GameShots(string name)
        {
            steps.Add(() => RenderGame(name + "-hud", false));
            steps.Add(() => Game1.activeClickableMenu = new GameMenu(0, -1, false));
            steps.Add(() => { RenderGame(name + "-menu", true); Game1.activeClickableMenu = null; });
            steps.Add(() => Game1.activeClickableMenu = new DialogueBox("This is a dialogue box. Can you still read the words easily?"));
            steps.Add(() => { RenderGame(name + "-talk", true); Game1.activeClickableMenu = null; });
        }
        steps.Add(() => { original = Fingerprint(); Game1.addHUDMessage(new HUDMessage("A pop-up message", 2)); });
        GameShots("20-original");
        steps.Add(() => { SetGameColour(false, "8E4FD6"); SetGameColour(true, "3F7FCB"); Game1.addHUDMessage(new HUDMessage("A pop-up message", 2)); });
        steps.Add(() => Log($"tint applied: textures changed={Fingerprint() != original}"));
        GameShots("21-tinted");
        Show("22-colours-menus", Tab.Colours, "");
        steps.Add(() => { SetGameColour(false, ""); SetGameColour(true, ""); });
        steps.Add(() => Log($"original restored exactly={Fingerprint() == original}"));
        steps.Add(() => SetGameColour(false, "E0679F"));
        steps.Add(() => SetGameColour(false, "4E9B52"));
        steps.Add(() => SetGameColour(false, ""));
        steps.Add(() => Log($"after switching twice, restored exactly={Fingerprint() == original}"));

        steps.Add(() =>
        {
            UsePreset("Neon Purple");
            var linus = Finder.People("linus").First();
            Tracker.Track(linus);
            UpdateTodayText();
            _chat.Show("viewer: !where abigail", "Abigail is at Pierre's General Store. 😀 unsupported characters are replaced");
            _chat.Show("viewer: !get pufferfish", string.Join(". ", Guide.Sources("(O)128")));
        });
        steps.Add(() => Render("12-hud", null));
        return steps;
    }

    void Render2(string name, IClickableMenu menu)
    {
        var previous = Game1.activeClickableMenu;
        Game1.activeClickableMenu = menu;
        RenderGame(name, true);
        Game1.activeClickableMenu = previous;
    }

    /// <summary>The game's own HUD or open menu, drawn with the game's sprite batch.</summary>
    void RenderGame(string name, bool menuOnly)
    {
        var device = Game1.graphics.GraphicsDevice;
        int w = Game1.uiViewport.Width, h = Game1.uiViewport.Height;
        using var target = new RenderTarget2D(device, w, h);
        var previous = device.GetRenderTargets();
        device.SetRenderTarget(target);
        device.Clear(new Color(60, 90, 60));
        var b = Game1.spriteBatch;
        b.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, SamplerState.PointClamp);
        try
        {
            if (menuOnly) Game1.activeClickableMenu?.draw(b);
            else
            {
                CallGame("drawHUD");
                foreach (var menu in Game1.onScreenMenus.ToList()) menu.draw(b);
                DrawOverlay(b);
                for (int i = 0; i < Game1.hudMessages.Count; i++)
                {
                    Game1.hudMessages[i].transparency = 1f;
                    int row = 0;
                    Game1.hudMessages[i].draw(b, i, ref row);
                }
            }
        }
        catch (Exception ex) { Log($"FAIL draw {name}: {ex.Message}"); }
        finally
        {
            b.End();
            device.SetRenderTargets(previous);
        }
        using var file = File.Create(Path.Combine(_out, name + ".png"));
        target.SaveAsPng(file, w, h);
        Log($"rendered {name}");
    }

    static void CallGame(string method)
        => typeof(Game1).GetMethod(method, System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public)
            ?.Invoke(Game1.game1, null);

    void Render(string name, FinderMenu menu)
    {
        var device = Game1.graphics.GraphicsDevice;
        int w = Game1.uiViewport.Width, h = Game1.uiViewport.Height;
        using var target = new RenderTarget2D(device, w, h);
        using var batch = new SpriteBatch(device);
        var previous = device.GetRenderTargets();
        device.SetRenderTarget(target);
        device.Clear(new Color(60, 90, 60));
        batch.Begin(SpriteSortMode.Deferred, BlendState.AlphaBlend, SamplerState.PointClamp);
        try
        {
            if (menu != null) menu.draw(batch);
            else DrawOverlay(batch);
        }
        finally
        {
            batch.End();
            device.SetRenderTargets(previous);
        }
        using var file = File.Create(Path.Combine(_out, name + ".png"));
        target.SaveAsPng(file, w, h);
        Log($"rendered {name} {w}x{h}");
    }
}
#endif
