using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using StardewModdingAPI;
using StardewModdingAPI.Events;
using StardewValley;

namespace ValleyFinder;

public partial class ModEntry : Mod
{
    public ModConfig Config { get; private set; }
    public Theme Theme { get; private set; }
    public TwitchClient Twitch { get; } = new();
    public Tracker Tracker { get; } = new();
    public GameTint Tint { get; private set; }
    public Pictures Pictures { get; private set; }
    public Boosts Boosts { get; private set; }
    public PlaceAnywhere Placing { get; private set; }
    public Companions Companions { get; private set; }
    public Relics Relics { get; private set; }
    public Customise Customise { get; private set; }
    public Looks Looks { get; private set; }
    public Kitchen Kitchen { get; private set; }
    FileDrop _drop;
    public Villagers Villagers { get; } = new();
    public Plants Plants { get; } = new();
    public Antics Antics { get; } = new();
    public Builder Builder { get; } = new();
    public Butlers Butlers { get; } = new();
    public MapPainter Painter { get; } = new();
    public Tab LastTab { get; set; } = Tab.People;

    ChatHandler _chat;
    bool _connectedThisSession;
    string _todayText = "";
    string _findLabel;

    /// <summary>The finder opens only after Twitch has connected once since the game started.</summary>
    public bool Locked => Config.RequireTwitch && !_connectedThisSession;

    public override void Entry(IModHelper helper)
    {
        Config = helper.ReadConfig<ModConfig>();
        Theme = Theme.From(Config);
        _chat = new ChatHandler(this);
        Tint = new GameTint(helper, () => Config);
        Boosts = new Boosts(() => Config);
        Placing = new PlaceAnywhere(ModManifest.UniqueID, Warn);
        Companions = new Companions(ModManifest.UniqueID, Warn);
        Relics = new Relics(ModManifest.UniqueID, Warn);
        Customise = new Customise(() => Config);
        Looks = new Looks(ModManifest.UniqueID, Warn);
        Kitchen = new Kitchen(ModManifest.UniqueID, Relics, Warn);
        // each day starts clean: no sidekick, no meal still working, nobody giant in the save
        helper.Events.GameLoop.DayEnding += (_, _) =>
        {
            Villagers.Dismiss();
            Villagers.RestoreSizes();
            Antics.PutEverythingBack();
            Relics.ClearMeals();
            Builder.Off();
        };
        helper.Events.GameLoop.Saving += (_, _) => Villagers.RestoreSizes();
        // next to the saves rather than in the mod folder, so an update can't remove them
        Pictures = new Pictures(Monitor, Path.Combine(Constants.DataPath, "ValleyFinderPictures"));

        helper.Events.GameLoop.GameLaunched += OnLaunched;
        helper.Events.GameLoop.SaveLoaded += (_, _) => { Guide.Reset(); Spawner.Reset(); Placing.Reset(); Companions.Reset(); Relics.Reset(); Painter.Reset(); Customise.Reset(); Villagers.Reset(); Antics.Reset(); Builder.Off(); Butlers.Reset(); Tracker.Stop(); Pictures.Preload(); };
        helper.Events.GameLoop.DayStarted += (_, _) => { Tracker.NewDay(); Tracker.Warm(); UpdateTodayText(); };
        helper.Events.GameLoop.ReturnedToTitle += (_, _) => { Tracker.Stop(); Placing.Off(); Companions.Reset(); Relics.Reset(); Painter.Reset(); Customise.Reset(); Villagers.Reset(); Antics.Reset(); Builder.Off(); Butlers.Reset(); _todayText = ""; };
        // nothing summoned or switched on may be caught up in a save
        helper.Events.GameLoop.DayEnding += (_, _) => { Companions.SendMountsAway(); Relics.Pause(); Customise.RestoreWater(); };
        helper.Events.GameLoop.Saving += (_, _) => Companions.SendMountsAway();
        helper.Events.GameLoop.UpdateTicked += OnTick;
        helper.Events.Input.ButtonPressed += OnButton;
        helper.Events.Display.RenderedWorld += (_, e) => { if (Context.IsWorldReady && !Game1.eventUp) Tracker.DrawWorld(e.SpriteBatch, Theme); };
        helper.Events.Display.RenderedWorld += (_, e) =>
        {
            if (Placing.Active && Context.IsPlayerFree && PlaceAnywhere.AllowedHere(Game1.currentLocation))
                Placing.DrawCursor(e.SpriteBatch, Helper.Input.GetCursorPosition().Tile, Theme.Accent);
        };
        helper.Events.Display.RenderedWorld += (_, e) =>
        {
            if (!Context.IsWorldReady) return;
            Customise.DrawFilter(e.SpriteBatch);
            if (Builder.Active && Context.IsPlayerFree) Builder.DrawCursor(e.SpriteBatch, Helper.Input.GetCursorPosition().Tile);
            if (Butlers.Choosing != Butlers.Pointing.None && Context.IsPlayerFree) Butlers.DrawChoosing(e.SpriteBatch, Helper.Input.GetCursorPosition().Tile);
            if (Painter.Active && Context.IsPlayerFree) Painter.DrawCursor(e.SpriteBatch, Helper.Input.GetCursorPosition().Tile, Theme.Accent);
        };
        helper.Events.Display.RenderedHud += OnHud;
        helper.Events.Display.RenderedStep += (_, e) =>
        {
            if (e.Step != StardewValley.Mods.RenderSteps.World_Sorted || !Context.IsWorldReady || Game1.eventUp) return;
            Placing.DrawDecorations(e.SpriteBatch);
            Plants.Draw(e.SpriteBatch);
            Antics.Draw(e.SpriteBatch);
            Companions.Draw(e.SpriteBatch);
            Butlers.Draw(e.SpriteBatch);
            if (Config.ShowPictures) Pictures.DrawWorld(e.SpriteBatch, (Game1.activeClickableMenu as PlaceMenu)?.Moving);
        };
        helper.ConsoleCommands.Add("vf_find", "Search the Valley Finder. Usage: vf_find <name>", ConsoleFind);

        SetupSelfTest();
    }

    partial void SetupSelfTest();

    void OnLaunched(object sender, GameLaunchedEventArgs e)
    {
        // the window exists by now
        _drop = new FileDrop(Warn);
        // the interface sprites load before mods do, so saved colours are painted on now
        if (GameTint.Choice(Config.GameMenuColour) != null || GameTint.Choice(Config.GameHudColour) != null)
            Tint.Refresh();
        if (TwitchClient.CleanChannel(Config.TwitchChannel) != "")
            Twitch.Start(Config.TwitchChannel);
    }

    public void SaveConfig() => Helper.WriteConfig(Config);

    public void Warn(string message) => Monitor.Log(message, LogLevel.Warn);

    public void UsePreset(string name)
    {
        var preset = Theme.Presets.FirstOrDefault(p => p.Name == name);
        if (preset.Name == null) return;
        Config.Theme = preset.Name;
        Config.PanelColour = preset.Panel;
        Config.AccentColour = preset.Accent;
        Config.TextColour = preset.Text;
        Theme = Theme.From(Config);
        SaveConfig();
    }

    /// <summary>Colour the game's menus or HUD; an empty value puts the original back.</summary>
    public void SetGameColour(bool hud, string hex)
    {
        if (hud) Config.GameHudColour = hex;
        else Config.GameMenuColour = hex;
        SaveConfig();
        Tint.Refresh();
    }

    /// <summary>0 = background, 1 = highlight, 2 = text.</summary>
    public void SetColour(int which, Color colour)
    {
        var hex = Theme.Hex(colour);
        if (which == 0) Config.PanelColour = hex;
        else if (which == 1) Config.AccentColour = hex;
        else Config.TextColour = hex;
        Config.Theme = "Custom";
        Theme = Theme.From(Config);
    }

    void OnTick(object sender, UpdateTickedEventArgs e)
    {
        if (Twitch.Connected) _connectedThisSession = true;
        Pictures.Pump();
        if (_drop?.Take() is { Count: > 0 } dropped) TakeDropped(dropped);
        if (!Context.IsWorldReady)
        {
            Twitch.Commands.Clear();
            return;
        }
        // every tick, so a hit is healed before the next one lands
        Boosts.Update();
        Relics.Update();
        Companions.Update();
        Butlers.Update();
        Villagers.Update();
        Antics.Update();
        // paints the farmer ready for resizing; never done while the world is being drawn
        Looks.Prepare();
        Customise.Update(Game1.currentGameTime.ElapsedGameTime.Milliseconds);
        // painted maps: put the changes on whichever map is showing
        if (Game1.currentLocation != null && !Game1.eventUp)
        {
            Painter.Sync();
            // a button the mod has taken from the game reads as "blocked", not "down", while it is held
            Painter.Drag(Context.IsPlayerFree && Helper.Input.IsSuppressed(SButton.MouseLeft) && !OverHud(), Helper.Input.GetCursorPosition().Tile);
        }
        if (e.IsMultipleOf(15))
        {
            if (Game1.currentLocation != null && !Game1.eventUp) Tracker.Update();
            if (!Locked) _chat.Process();
        }
        if (e.IsMultipleOf(300) || (_todayText == "" && e.IsMultipleOf(30))) UpdateTodayText();
    }

    /// <summary>
    /// Pictures dragged onto the game: copied into the pictures folder and, from the Pictures tab or
    /// while just playing, put on the mouse ready to be placed.
    /// </summary>
    void TakeDropped(List<string> paths)
    {
        var added = paths.Where(File.Exists).Select(Pictures.Import).Where(n => n != null).ToList();
        if (!Context.IsWorldReady)
        {
            Monitor.Log($"Added {added.Count} dropped picture(s).", LogLevel.Info);
            return;
        }
        if (added.Count == 0)
        {
            Game1.showRedMessage("Only pictures can be dropped here: PNG, JPG, GIF, BMP or WEBP.");
            return;
        }
        var finder = Game1.activeClickableMenu as FinderMenu;
        finder?.Added(added[0]);
        Game1.playSound("coin");
        Game1.addHUDMessage(new HUDMessage(added.Count == 1 ? $"Added {added[0]} to your pictures." : $"Added {added.Count} pictures.") { noIcon = true });

        // other menus (inventory, a shop...) and cutscenes are left alone
        bool ready = finder != null ? finder.OnPictures : Game1.activeClickableMenu == null && Context.IsPlayerFree;
        if (!ready) return;
        var place = new PlaceMenu(this, added[0], onScreen: false);
        if (!place.Usable) return;
        finder?.exitThisMenu(false);
        Game1.activeClickableMenu = place;
    }

    void UpdateTodayText()
    {
        if (!Context.IsWorldReady || !Config.ShowTodayWidget) return;
        try
        {
            var birthdays = Finder.Birthdays(0);
            _todayText = "Luck: " + Finder.LuckText()
                + (birthdays.Count > 0 ? "  |  Birthday: " + string.Join(", ", birthdays.Select(b => b.Npc.displayName)) : "");
        }
        catch (Exception ex) { Warn("Today box failed: " + ex.Message); }
    }

    static Rectangle HudButton => new(12, Game1.uiViewport.Height - 56, 130, 44);

    bool ShowOverlay => Context.IsWorldReady && !Game1.eventUp && Game1.displayHUD && !Game1.game1.takingMapScreenshot;

    void OnHud(object sender, RenderedHudEventArgs e)
    {
        if (ShowOverlay) DrawOverlay(e.SpriteBatch);
    }

    void DrawOverlay(SpriteBatch b)
    {
        // under the finder's own boxes
        if (Config.ShowPictures) Pictures.DrawScreen(b, (Game1.activeClickableMenu as PlaceMenu)?.Moving);
        if (Game1.activeClickableMenu == null)
        {
            if (Config.ShowHudButton)
                Draw.Button(b, HudButton, _findLabel ??= $"Find ({Config.OpenMenuKey})", Theme);
            if (Config.ShowTodayWidget && _todayText != "")
            {
                var text = Draw.Clean(_todayText);
                var size = Game1.smallFont.MeasureString(text) * 0.75f;
                int y = Game1.uiViewport.Height - (Config.ShowHudButton ? 100 : 48);
                var box = new Rectangle(12, y, (int)size.X + 20, 34);
                Draw.Panel(b, box, Theme);
                Draw.Line(b, text, new Vector2(box.X + 10, box.Y + 7), Theme.Text, box.Width, 0.75f);
            }
        }
        if (Placing.Active && Game1.activeClickableMenu == null) DrawPlacingHint(b);
        else if (Painter.Active && Game1.activeClickableMenu == null)
            DrawHint(b, $"MAP PAINTER   Right click: copy   Left click: paint   Delete: rub out   Z: undo   {Config.PainterKey}: stop");
        if (Builder.Active && Game1.activeClickableMenu == null)
            DrawHint(b, Builder.Removing ? "TAKE DOWN   Left click: a building made here   Right click: stop"
                : "BUILD   Left click: put it up   Right click: stop");
        if (Butlers.Choosing != Butlers.Pointing.None && Game1.activeClickableMenu == null)
            DrawHint(b, Butlers.Choosing == Butlers.Pointing.Post ? "BUTLER   Left click: work here   Right click: cancel"
                : "BUTLER   Left click a chest: put loot in it   Right click: cancel");
        Tracker.DrawHud(b, Theme);
        _chat.Draw(b, Theme);
    }

    void DrawPlacingHint(SpriteBatch b)
    {
        var text = PlaceAnywhere.AllowedHere(Game1.currentLocation)
            ? $"PLACE ANYWHERE   Left click: put down   Middle click or Delete: pick up   {Config.PlaceAnywhereKey}: off"
            : $"PLACE ANYWHERE doesn't work in here   {Config.PlaceAnywhereKey}: off";
        DrawHint(b, text);
    }

    void DrawHint(SpriteBatch b, string text)
    {
        var size = Game1.smallFont.MeasureString(text) * 0.75f;
        var box = new Rectangle((Game1.uiViewport.Width - (int)size.X - 28) / 2, 8, (int)size.X + 28, 36);
        Draw.Panel(b, box, Theme);
        Draw.Line(b, text, new Vector2(box.X + 14, box.Y + 8), Theme.Text, box.Width, 0.75f);
    }

    /// <summary>Whether the mouse is over the toolbar, clock or the like.</summary>
    bool OverHud()
    {
        var pointer = Utility.ModifyCoordinatesForUIScale(Helper.Input.GetCursorPosition().ScreenPixels);
        return Game1.displayHUD && Game1.onScreenMenus.Any(menu => menu.isWithinBounds((int)pointer.X, (int)pointer.Y));
    }

    /// <summary>The map painter's own buttons. Returns true when the game shouldn't see the press.</summary>
    bool PaintClick(ButtonPressedEventArgs e)
    {
        if (e.Button == SButton.MouseRight) Painter.Pick(e.Cursor.Tile);
        else if (e.Button is SButton.MouseMiddle or SButton.Delete) Painter.Erase(e.Cursor.Tile);
        else if (e.Button == SButton.Z) Game1.playSound(Painter.Undo() ? "dwop" : "cancel");
        else if (e.Button == SButton.MouseLeft && !OverHud()) Painter.Press(e.Cursor.Tile);
        else return false;
        return true;
    }

    bool BuildClick(ButtonPressedEventArgs e)
    {
        if (e.Button == SButton.MouseRight)
        {
            Builder.Off();
            Game1.playSound("bigDeSelect");
            return true;
        }
        if (e.Button != SButton.MouseLeft || OverHud()) return false;
        var problem = Builder.Removing ? Builder.TakeDown(e.Cursor.Tile) : Builder.Build(Builder.Choice, e.Cursor.Tile);
        if (problem != null) Game1.showRedMessage(problem);
        // one building per pick; taking down stays on until stopped
        else if (!Builder.Removing) Builder.Off();
        return true;
    }

    /// <summary>Right click picks a bush; Delete or middle click digs it up.</summary>
    bool PlantClick(ButtonPressedEventArgs e)
    {
        bool dig = Config.TakeBackKey.JustPressed();
        if (!dig && !e.Button.IsActionButton()) return false;
        var plant = Plants.At(e.Cursor.Tile) ?? (dig ? null : Plants.At(Game1.player.GetGrabTile()));
        // within a few steps, like anything else picked by hand
        if (plant == null || Vector2.Distance(plant.Tile, Game1.player.Tile) > 3f) return false;
        var message = dig ? Plants.Dig(plant) : Plants.Pick(plant);
        if (message != null) Game1.addHUDMessage(new HUDMessage(message) { noIcon = true });
        return true;
    }

    void OnButton(object sender, ButtonPressedEventArgs e)
    {
        if (!Context.IsWorldReady) return;
        if (Game1.activeClickableMenu is PlaceMenu) return;
        if (Game1.activeClickableMenu is FinderMenu open)
        {
            if (Config.OpenMenuKey.JustPressed()) open.exitThisMenu();
            return;
        }
        if (Config.StopTrackingKey.JustPressed() && Tracker.Active)
        {
            Tracker.Stop();
            Game1.playSound("cancel");
            return;
        }
        if (!Context.IsPlayerFree) return;
        if (Config.WheelKey.JustPressed())
        {
            Helper.Input.Suppress(e.Button);
            Game1.activeClickableMenu = new WheelMenu(this, e.Button);
            return;
        }
        if (Config.PlaceAnywhereKey.JustPressed())
        {
            Builder.Off();
            Painter.Off();
            Placing.Toggle();
            return;
        }
        if (Config.PainterKey.JustPressed())
        {
            Builder.Off();
            Placing.Off();
            Painter.Toggle();
            return;
        }

        // in the same coordinates the HUD is drawn in, whatever the UI scale and zoom are
        var pointer = Utility.ModifyCoordinatesForUIScale(e.Cursor.ScreenPixels);
        bool clickedButton = false;
        if (Config.ShowHudButton && Game1.displayHUD && e.Button == SButton.MouseLeft)
        {
            clickedButton = HudButton.Contains((int)pointer.X, (int)pointer.Y);
        }
        if (clickedButton || Config.OpenMenuKey.JustPressed())
        {
            Helper.Input.Suppress(e.Button);
            Game1.activeClickableMenu = new FinderMenu(this);
            Game1.playSound("bigSelect");
            return;
        }
        if (Painter.Active)
        {
            if (PaintClick(e)) Helper.Input.Suppress(e.Button);
            return;
        }
        if (Builder.Active)
        {
            if (BuildClick(e)) Helper.Input.Suppress(e.Button);
            return;
        }
        if (Butlers.Choosing != Butlers.Pointing.None)
        {
            if (e.Button == SButton.MouseRight) { Butlers.StopChoosing(); Game1.playSound("bigDeSelect"); }
            else if (e.Button == SButton.MouseLeft && !OverHud())
            {
                if (Butlers.Point(e.Cursor.Tile) is { } cannot) Game1.showRedMessage(cannot);
                else Game1.playSound("dwop");
            }
            else return;
            Helper.Input.Suppress(e.Button);
            return;
        }
        if (Config.ThrowKey.JustPressed())
        {
            if (Antics.Throw(e.Cursor.AbsolutePixels) is { } cannot) Game1.showRedMessage(cannot);
            return;
        }
        if (Config.SitKey.JustPressed())
        {
            if (Antics.SitToggle() is { } cannot) Game1.showRedMessage(cannot);
            return;
        }
        if (PlantClick(e)) { Helper.Input.Suppress(e.Button); return; }
        // the held item's own power comes first; the toolbar and the like keep working
        bool onHud = Game1.onScreenMenus.Any(menu => menu.isWithinBounds((int)pointer.X, (int)pointer.Y));
        if (e.Button == SButton.MouseLeft && !onHud && Relics.Use(e.Cursor.Tile)) { Helper.Input.Suppress(e.Button); return; }
        if (e.Button == SButton.MouseLeft && !onHud && Antics.FishClick(e.Cursor.Tile)) { Helper.Input.Suppress(e.Button); return; }
        if (Placing.Click(e.Button, Config, e.Cursor.Tile, pointer)) Helper.Input.Suppress(e.Button);
    }

    void ConsoleFind(string command, string[] args)
    {
        if (!Context.IsWorldReady) { Monitor.Log("Load a save first.", LogLevel.Info); return; }
        if (Locked) { Monitor.Log("Connect Twitch first (open the menu in game).", LogLevel.Info); return; }
        var query = string.Join(' ', args);
        foreach (var hit in Finder.People(query).Concat(Finder.Items(query)).Concat(Finder.Places(query)).Take(20))
            Monitor.Log($"{hit.Title}: {hit.Sub}", LogLevel.Info);
    }
}
