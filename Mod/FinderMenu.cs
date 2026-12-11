using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using StardewValley;
using StardewValley.Menus;

namespace ValleyFinder;

public enum Tab { People, Items, Ready, Places, HowTo, Today, Twitch, Boosts, Magic, Pictures, Colours }

public enum BoostPage { Body, Backpack, Money, Spawner, Skills, Abilities }

public enum Paint { GameMenus, GameHud, Finder }

/// <summary>The in-game window. Drawn with flat shapes so every part follows the chosen colours.</summary>
public partial class FinderMenu : IClickableMenu, IKeyboardSubscriber
{
    static readonly (Tab Tab, string Label)[] Tabs =
    {
        (Tab.People, "People"), (Tab.Items, "My stuff"), (Tab.Ready, "Ready"), (Tab.Places, "Places"),
        (Tab.HowTo, "How to get"), (Tab.Today, "Today"), (Tab.Twitch, "Twitch"), (Tab.Boosts, "Boosts"), (Tab.Magic, "Magic"), (Tab.Pictures, "Pictures"), (Tab.Colours, "Customise")
    };

    static string _lastQuery = "";
    static Paint _painting = Paint.GameMenus;

    static readonly (string Name, string Hex)[] GameColours =
    {
        ("Original", ""), ("Purple", "8E4FD6"), ("Pink", "E0679F"), ("Red", "C0453F"),
        ("Gold", "D89B25"), ("Green", "4E9B52"), ("Blue", "3F7FCB"), ("Slate", "5E6B80")
    };

    // the colour being mixed for the game while a bar is dragged; applied when the mouse is let go
    Color? _mix;

    readonly ModEntry _mod;
    Tab _tab;
    string _query;
    List<Hit> _hits = new();
    Hit _selected;
    List<string> _details = new();
    List<string> _today = new();
    int _scroll;
    int _refreshIn = -1;
    string _channelText;
    bool _typingChannel;

    // click targets rebuilt every draw
    readonly List<(Rectangle Box, Action Click)> _buttons = new();
    readonly List<(Rectangle Box, int Colour, int Channel)> _sliders = new();
    (int Colour, int Channel)? _dragging;

    Theme T => _mod.Theme;
    ModConfig Config => _mod.Config;
    bool Locked => _mod.Locked;
    bool HasSearch => _tab is Tab.People or Tab.Items or Tab.Ready or Tab.Places or Tab.HowTo;

    public FinderMenu(ModEntry mod, Tab? tab = null)
    {
        _mod = mod;
        _tab = tab ?? (mod.Locked ? Tab.Twitch : mod.LastTab);
        _query = _lastQuery;
        _channelText = mod.Config.TwitchChannel ?? "";
        Resize();
        Open(_tab);
        Game1.keyboardDispatcher.Subscriber = this;
    }

    /// <summary>The window, opened straight onto a page of the Magic tab.</summary>
    internal static FinderMenu OnMagic(ModEntry mod, MagicPage page)
    {
        _magicPage = page;
        return new FinderMenu(mod, Tab.Magic);
    }

    internal static FinderMenu OnSpawner(ModEntry mod)
    {
        mod.Config.BoostsEnabled = true;
        _boostPage = BoostPage.Spawner;
        return new FinderMenu(mod, Tab.Boosts);
    }

    void Resize()
    {
        width = Math.Min(1180, Game1.uiViewport.Width - 48);
        height = Math.Min(760, Game1.uiViewport.Height - 48);
        xPositionOnScreen = (Game1.uiViewport.Width - width) / 2;
        yPositionOnScreen = (Game1.uiViewport.Height - height) / 2;
    }

    public override void gameWindowSizeChanged(Rectangle oldBounds, Rectangle newBounds) => Resize();

    protected override void cleanupBeforeExit()
    {
        if (Game1.keyboardDispatcher.Subscriber == this) Game1.keyboardDispatcher.Subscriber = null;
        _mod.SaveConfig();
    }

    internal void Open(Tab tab)
    {
        if (Locked && !Free(tab)) tab = Tab.Twitch;
        _tab = tab;
        _picking = false;
        if (tab is not (Tab.Twitch or Tab.Colours)) _mod.LastTab = tab;
        if (tab == Tab.Pictures) _files = _mod.Pictures.Files();
        _typingChannel = tab == Tab.Twitch && !_mod.Twitch.Running;
        _scroll = 0;
        _selected = null;
        Refresh();
    }

    internal void SetQuery(string query)
    {
        _query = query;
        _lastQuery = query;
        _scroll = 0;
        _selected = null;
        Refresh();
    }

    void Refresh()
    {
        try
        {
            _hits = _tab switch
            {
                Tab.People => Finder.People(_query),
                Tab.Items => Finder.Items(_query),
                Tab.Ready => Finder.Ready(_query),
                Tab.Places => Finder.Places(_query),
                Tab.HowTo => Guide.Search(_query),
                _ => new List<Hit>()
            };
            if (_tab == Tab.Today)
            {
                _today = Finder.TodayLines();
                _hits = Finder.Birthdays(14).Select(p => new Hit
                {
                    Title = p.Npc.displayName,
                    Sub = p.InDays == 0 ? "Birthday TODAY!" : p.InDays == 1 ? "Birthday tomorrow" : $"Birthday in {p.InDays} days",
                    Location = p.Npc.currentLocation,
                    Tile = p.Npc.currentLocation == null ? null : p.Npc.TilePoint,
                    Npc = p.Npc,
                    Details = () => new List<string> { "Loves: " + string.Join(", ", Finder.LovedGifts(p.Npc)) }
                }).ToList();
            }
            Select(_selected == null ? _hits.FirstOrDefault() : _hits.FirstOrDefault(h => h.Title == _selected.Title && h.Sub == _selected.Sub) ?? _hits.FirstOrDefault());
        }
        catch (Exception ex)
        {
            _mod.Warn("Search failed: " + ex);
            _hits = new List<Hit>();
            Select(null);
        }
    }

    internal void Select(Hit hit)
    {
        _selected = hit;
        try { _details = hit?.Details?.Invoke() ?? new List<string>(); }
        catch (Exception ex) { _mod.Warn("Details failed: " + ex); _details = new List<string>(); }
    }

    public override void update(GameTime time)
    {
        base.update(time);
        // waits for a pause in typing, because searching every chest and location isn't free
        if (_refreshIn > 0 && --_refreshIn == 0) { _selected = null; _scroll = 0; Refresh(); }
        if (_dragging != null)
        {
            if (Mouse.GetState().LeftButton == ButtonState.Pressed) Slide(Game1.getMouseX(true));
            else
            {
                _dragging = null;
                if (_painting == Paint.Finder || _mix == null) _mod.SaveConfig();
                else _mod.SetGameColour(_painting == Paint.GameHud, Theme.Hex(_mix.Value));
                _mix = null;
            }
        }
    }

    // ---------------------------------------------------------------- keyboard

    public bool Selected { get; set; } = true;

    public void RecieveTextInput(char inputChar) => Type(inputChar.ToString());
    public void RecieveTextInput(string text) => Type(text);
    public void RecieveSpecialInput(Keys key) { }

    public void RecieveCommandInput(char command)
    {
        if (command != '\b') return;
        if (BoostTyping(BoostPage.Money))
        {
            if (_money.Length > 0) _money = _money[..^1];
            return;
        }
        if (BoostTyping(BoostPage.Spawner))
        {
            if (_spawnQuery.Length > 0) { _spawnQuery = _spawnQuery[..^1]; _scroll = 0; _spawns = null; }
            return;
        }
        if (NamingFarm)
        {
            if (_names[_nameBox]?.Length > 0) _names[_nameBox] = _names[_nameBox][..^1];
            return;
        }
        if (NamingDish)
        {
            if (_dishName.Length > 0) _dishName = _dishName[..^1];
            return;
        }
        if (NamingItem)
        {
            if (_relicName.Length > 0) _relicName = _relicName[..^1];
            return;
        }
        if (_typingChannel && _tab == Tab.Twitch)
        {
            if (_channelText.Length > 0) _channelText = _channelText[..^1];
        }
        else if (HasSearch && _query.Length > 0)
        {
            _query = _lastQuery = _query[..^1];
            _refreshIn = 15;
        }
    }

    void Type(string text)
    {
        text = new string(text.Where(c => !char.IsControl(c)).ToArray());
        if (text.Length == 0) return;
        if (BoostTyping(BoostPage.Money))
        {
            var digits = new string(text.Where(c => c >= '0' && c <= '9').ToArray());
            if (_money.Length + digits.Length <= 8) _money += digits;
            return;
        }
        if (BoostTyping(BoostPage.Spawner))
        {
            if (_spawnQuery.Length + text.Length <= 40) { _spawnQuery += text; _scroll = 0; _spawns = null; }
            return;
        }
        if (NamingFarm)
        {
            if ((_names[_nameBox]?.Length ?? 0) + text.Length <= 24) _names[_nameBox] += text;
            return;
        }
        if (NamingDish)
        {
            if (_dishName.Length + text.Length <= 28) _dishName += text;
            return;
        }
        if (NamingItem)
        {
            if (_relicName.Length + text.Length <= 28) _relicName += text;
            return;
        }
        if (_typingChannel && _tab == Tab.Twitch)
        {
            if (_channelText.Length + text.Length <= 60) _channelText += text;
        }
        else if (HasSearch && _query.Length + text.Length <= 40)
        {
            _query = _lastQuery = _query + text;
            _refreshIn = 15;
        }
    }

    public override void receiveKeyPress(Keys key)
    {
        // don't call base: it would close the menu when typing a word with "e" in it
        if (key == Keys.Escape)
        {
            if (Picking) ClosePicker();
            else exitThisMenu();
            return;
        }
        if (key == Keys.Enter)
        {
            if (NamingItem) { MakeRelic(); return; }
            if (NamingDish) { CookDish(); return; }
            if (NamingFarm) { SaveNames(); return; }
            if (BoostTyping(BoostPage.Money)) { AddTypedMoney(); return; }
            if (BoostTyping(BoostPage.Spawner)) { Spawn(); return; }
            if (_tab == Tab.Twitch && _typingChannel) Connect();
            else if (_selected?.CanTrack == true) Go(_selected);
        }
    }

    // ---------------------------------------------------------------- mouse

    public override void receiveLeftClick(int x, int y, bool playSound = true)
    {
        if (Picking)
        {
            // outside the pop-up closes it, not the whole menu
            if (!_pickerBox.Contains(x, y)) { ClosePicker(); return; }
        }
        else if (!new Rectangle(xPositionOnScreen, yPositionOnScreen, width, height).Contains(x, y)) { exitThisMenu(); return; }
        foreach (var slider in _sliders)
            if (slider.Box.Contains(x, y))
            {
                _dragging = (slider.Colour, slider.Channel);
                Slide(x);
                return;
            }
        foreach (var button in _buttons.ToList())
            if (button.Box.Contains(x, y))
            {
                Game1.playSound("smallSelect");
                button.Click();
                return;
            }
    }

    /// <summary>Tabs that work before Twitch is connected.</summary>
    static bool Free(Tab tab) => tab is Tab.Twitch or Tab.Boosts or Tab.Magic or Tab.Pictures or Tab.Colours;

    public override void receiveScrollWheelAction(int direction)
    {
        _scroll = Math.Max(0, _scroll - Math.Sign(direction) * 2);
    }

    void Go(Hit hit)
    {
        _mod.Tracker.Track(hit);
        exitThisMenu();
    }

    void Connect()
    {
        var channel = TwitchClient.CleanChannel(_channelText);
        if (channel == "") { Game1.playSound("cancel"); return; }
        _channelText = channel;
        Config.TwitchChannel = channel;
        _mod.SaveConfig();
        _mod.Twitch.Start(channel);
        _typingChannel = false;
    }

    void Disconnect()
    {
        _mod.Twitch.Stop();
        _typingChannel = true;
    }

    // ---------------------------------------------------------------- drawing

    void Add(SpriteBatch b, Rectangle box, string label, Action click, bool selected = false, bool enabled = true)
    {
        ValleyFinder.Draw.Button(b, box, label, T, selected, enabled);
        if (enabled) _buttons.Add((box, click));
    }

    void Text(SpriteBatch b, string text, int x, int y, Color? colour = null, int maxWidth = 2000, float scale = 1f)
        => ValleyFinder.Draw.Line(b, text, new Vector2(x, y), colour ?? T.Text, maxWidth, scale);

    public override void draw(SpriteBatch b)
    {
        _buttons.Clear();
        _sliders.Clear();
        ValleyFinder.Draw.Rect(b, new Rectangle(0, 0, Game1.uiViewport.Width, Game1.uiViewport.Height), Color.Black * 0.45f);
        var window = new Rectangle(xPositionOnScreen, yPositionOnScreen, width, height);
        ValleyFinder.Draw.Panel(b, window, T);

        int x = window.X + 20, y = window.Y + 14, inner = window.Width - 40;
        Text(b, "GAZZA'S VALLEY FINDER", x, y, T.Accent);
        var status = _mod.Twitch.Connected ? "Twitch: #" + _mod.Twitch.Channel : "Twitch: " + _mod.Twitch.Status;
        var statusWidth = (int)Math.Min(inner / 2, Game1.smallFont.MeasureString(ValleyFinder.Draw.Clean(status)).X);
        Text(b, status, window.Right - 90 - statusWidth, y, _mod.Twitch.Connected ? T.Text : T.Faded, inner / 2);
        Add(b, new Rectangle(window.Right - 62, window.Y + 10, 46, 40), "X", () => exitThisMenu());

        y += 48;
        int tabWidth = inner / Tabs.Length;
        for (int i = 0; i < Tabs.Length; i++)
        {
            var tab = Tabs[i].Tab;
            bool allowed = !Locked || Free(tab);
            Add(b, new Rectangle(x + i * tabWidth, y, tabWidth - 6, 44), Tabs[i].Label, () => Open(tab), tab == _tab, allowed);
        }
        y += 56;
        var body = new Rectangle(x, y, inner, window.Bottom - y - 18);

        if (_tab == Tab.Twitch) DrawTwitch(b, body);
        else if (_tab == Tab.Colours) DrawCustomise(b, body);
        else if (_tab == Tab.Pictures) DrawPictures(b, body);
        else if (_tab == Tab.Boosts) DrawBoosts(b, body);
        else if (_tab == Tab.Magic) DrawMagic(b, body);
        else if (_tab == Tab.Today) DrawToday(b, body);
        else DrawSearch(b, body);

        // a pop-up sits over everything else and takes the clicks
        if (Picking) DrawPicker(b, window);

        drawMouse(b);
    }

    void DrawSearch(SpriteBatch b, Rectangle body)
    {
        var search = new Rectangle(body.X, body.Y, body.Width, 46);
        ValleyFinder.Draw.Rect(b, search, T.Soft);
        ValleyFinder.Draw.Border(b, search, T.Accent, 2);
        bool caret = Game1.currentGameTime.TotalGameTime.Milliseconds < 500;
        if (_query.Length == 0)
            Text(b, "Just start typing to search..." + (caret ? " |" : ""), search.X + 14, search.Y + 10, T.Faded);
        else
        {
            Text(b, _query + (caret ? "|" : ""), search.X + 14, search.Y + 10, null, search.Width - 140);
            Add(b, new Rectangle(search.Right - 100, search.Y + 5, 92, 36), "Clear", () => SetQuery(""));
        }
        DrawList(b, new Rectangle(body.X, body.Y + 56, body.Width, body.Height - 56));
    }

    void DrawList(SpriteBatch b, Rectangle area)
    {
        int listWidth = (int)(area.Width * 0.52f);
        const int row = 58;
        int visible = Math.Max(1, (area.Height - 28) / row);
        _scroll = Math.Clamp(_scroll, 0, Math.Max(0, _hits.Count - visible));

        for (int i = 0; i < visible && i + _scroll < _hits.Count; i++)
        {
            var hit = _hits[i + _scroll];
            var box = new Rectangle(area.X, area.Y + i * row, listWidth, row - 6);
            bool chosen = hit == _selected;
            bool hover = box.Contains(Game1.getMouseX(), Game1.getMouseY());
            ValleyFinder.Draw.Rect(b, box, chosen ? Color.Lerp(T.Soft, T.Accent, 0.4f) : hover ? Color.Lerp(T.Soft, T.Accent, 0.2f) : T.Soft);
            if (chosen) ValleyFinder.Draw.Rect(b, new Rectangle(box.X, box.Y, 5, box.Height), T.Accent);
            var icon = new Rectangle(box.X + 12, box.Y + 4, 44, 44);
            if (hit.Npc != null) ValleyFinder.Draw.Character(b, hit.Npc, icon);
            else if (hit.ItemId != null) ValleyFinder.Draw.Item(b, hit.ItemId, icon);
            Text(b, hit.Title, box.X + 66, box.Y + 3, null, box.Width - 76);
            Text(b, hit.Sub, box.X + 66, box.Y + 28, T.Faded, box.Width - 76, 0.75f);
            _buttons.Add((box, () => { if (_selected == hit && hit.CanTrack) Go(hit); else Select(hit); }));
        }
        if (_hits.Count == 0) Text(b, "Nothing found.", area.X + 8, area.Y + 8, T.Faded);
        else Text(b, $"{_scroll + 1}-{Math.Min(_scroll + visible, _hits.Count)} of {_hits.Count}  (mouse wheel scrolls)",
            area.X, area.Bottom - 22, T.Faded, listWidth, 0.7f);

        var side = new Rectangle(area.X + listWidth + 16, area.Y, area.Width - listWidth - 16, area.Height);
        ValleyFinder.Draw.Rect(b, side, T.Soft);
        if (_selected == null) return;

        var portrait = new Rectangle(side.X + 14, side.Y + 14, 72, 72);
        if (_selected.Npc != null) ValleyFinder.Draw.Character(b, _selected.Npc, portrait);
        else if (_selected.ItemId != null) ValleyFinder.Draw.Item(b, _selected.ItemId, portrait);
        Text(b, _selected.Title, side.X + 100, side.Y + 22, T.Accent, side.Width - 114);
        Text(b, _selected.Sub, side.X + 100, side.Y + 52, T.Faded, side.Width - 114, 0.8f);

        int y = side.Y + 104;
        int bottom = side.Bottom - (_selected.CanTrack ? 70 : 14);
        const float scale = 0.8f;
        foreach (var detail in _details)
        {
            foreach (var line in ValleyFinder.Draw.Wrap(detail, side.Width - 28, scale))
            {
                if (y + 24 > bottom) break;
                Text(b, line, side.X + 14, y, null, side.Width - 20, scale);
                y += 24;
            }
            y += 8;
        }

        if (_selected.CanTrack)
        {
            var hit = _selected;
            Add(b, new Rectangle(side.X + 14, side.Bottom - 60, side.Width - 28, 46), "SHOW ME THE WAY", () => Go(hit), true);
        }
    }

    void DrawToday(SpriteBatch b, Rectangle body)
    {
        int y = body.Y;
        foreach (var line in _today)
        {
            Text(b, line, body.X + 4, y, null, body.Width);
            y += 30;
        }
        y += 8;
        Text(b, "Birthdays in the next two weeks", body.X + 4, y, T.Accent);
        y += 34;
        DrawList(b, new Rectangle(body.X, y, body.Width, body.Bottom - y));
    }

    void DrawTwitch(SpriteBatch b, Rectangle body)
    {
        int x = body.X + 4, y = body.Y;
        if (Locked)
        {
            Text(b, "Connect your Twitch channel to unlock the finder.", x, y, T.Accent, body.Width);
            y += 34;
        }
        Text(b, "Channel name (no password needed - the mod only reads chat)", x, y, T.Faded, body.Width, 0.8f);
        y += 28;

        var box = new Rectangle(x, y, Math.Min(420, body.Width - 200), 46);
        ValleyFinder.Draw.Rect(b, box, T.Soft);
        ValleyFinder.Draw.Border(b, box, _typingChannel ? T.Accent : T.Faded, 2);
        bool caret = _typingChannel && Game1.currentGameTime.TotalGameTime.Milliseconds < 500;
        Text(b, _channelText + (caret ? "|" : ""), box.X + 12, box.Y + 10, null, box.Width - 20);
        _buttons.Add((box, () => _typingChannel = true));
        var go = new Rectangle(box.Right + 12, y, 180, 46);
        if (_mod.Twitch.Running) Add(b, go, "Disconnect", Disconnect);
        else Add(b, go, "Connect", Connect, true);
        y += 54;
        Text(b, "Status: " + _mod.Twitch.Status, x, y, _mod.Twitch.Connected ? T.Accent : T.Faded, body.Width, 0.85f);
        y += 38;

        int w = (body.Width - 20) / 2;
        Add(b, new Rectangle(x, y, w, 42), "Chat commands: " + OnOff(Config.ChatCommandsEnabled), () => Config.ChatCommandsEnabled = !Config.ChatCommandsEnabled);
        Add(b, new Rectangle(x + w + 10, y, w, 42), "Answer cards on screen: " + OnOff(Config.ShowChatCards), () => Config.ShowChatCards = !Config.ShowChatCards);
        y += 50;
        Add(b, new Rectangle(x, y, w, 42), "Who can use !track: " + Config.WhoCanTrack, () =>
            Config.WhoCanTrack = Config.WhoCanTrack == "Mods" ? "Everyone" : Config.WhoCanTrack == "Everyone" ? "Off" : "Mods");
        Add(b, new Rectangle(x + w + 10, y, w, 42), $"Viewer cooldown: {Config.ViewerCooldownSeconds}s", () =>
            Config.ViewerCooldownSeconds = Config.ViewerCooldownSeconds >= 60 ? 5 : Config.ViewerCooldownSeconds + 5);
        y += 58;

        Text(b, "What your chat can type", x, y, T.Accent);
        y += 32;
        foreach (var line in new[]
        {
            "!where abigail  - where a person, item or place is",
            "!get pufferfish  - how to get something",
            "!gift sam  - what someone loves",
            "!today   !birthday   - the day at a glance",
            "!track linus  - point your arrow at it",
            "!love  - your farmer shows a heart"
        })
        {
            if (y + 22 > body.Bottom) break;
            Text(b, line, x, y, null, body.Width, 0.8f);
            y += 25;
        }
    }

    static string OnOff(bool on) => on ? "ON" : "OFF";

    // ---------------------------------------------------------------- pictures

    List<string> _files = new();
    string _file;
    bool _showPlaced;
    bool _browsing;
    bool _browseAllowed;
    List<string> _onPc = new();

    static List<string> PicturesOnThisPc()
    {
        var profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var folders = new[]
        {
            Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), Path.Combine(profile, "Downloads"),
            Environment.GetFolderPath(Environment.SpecialFolder.MyPictures)
        };
        var files = new List<FileInfo>();
        foreach (var folder in folders.Where(f => !string.IsNullOrEmpty(f) && Directory.Exists(f)).Distinct())
        {
            try { files.AddRange(new DirectoryInfo(folder).EnumerateFiles().Where(f => Pictures.IsPicture(f.Name))); }
            catch (Exception) { /* a folder Windows won't let us read is just left out */ }
        }
        return files.OrderByDescending(f => f.LastWriteTimeUtc).Take(200).Select(f => f.FullName).ToList();
    }

    void StartPlacing(string file, bool onScreen, Placed moving = null)
    {
        var place = new PlaceMenu(_mod, file, onScreen, moving);
        if (!place.Usable) { Game1.playSound("cancel"); return; }
        exitThisMenu(false);
        Game1.activeClickableMenu = place;
    }

    void OpenPicturesFolder()
    {
        try
        {
            Directory.CreateDirectory(_mod.Pictures.Folder);
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(_mod.Pictures.Folder) { UseShellExecute = true });
        }
        catch (Exception ex) { _mod.Warn("Couldn't open the folder: " + ex.Message); }
    }

    void DrawPictures(SpriteBatch b, Rectangle body)
    {
        int x = body.X + 4, y = body.Y;
        int half = (body.Width - 14) / 2;
        var placed = _mod.Pictures.Here().ToList();
        int part = (body.Width - 20) / 3;
        Add(b, new Rectangle(x, y, part, 44), "My pictures", () => { _showPlaced = _browsing = false; _scroll = 0; }, !_showPlaced && !_browsing);
        Add(b, new Rectangle(x + part + 6, y, part, 44), "Add from my PC", () => { _browsing = true; _showPlaced = false; _scroll = 0; }, _browsing);
        Add(b, new Rectangle(x + 2 * (part + 6), y, part, 44), $"Placed here ({placed.Count})", () => { _showPlaced = true; _browsing = false; _scroll = 0; }, _showPlaced);
        y += 56;

        int footer = body.Bottom - 44;
        int third = (body.Width - 20) / 3;
        Add(b, new Rectangle(x, footer, third, 42), "Open pictures folder", OpenPicturesFolder);
        Add(b, new Rectangle(x + third + 6, footer, third, 42), "Look for new ones", () => _files = _mod.Pictures.Files());
        Text(b, "Tip: drag picture files from your PC straight onto the game to add them.", x, footer - 28, T.Accent, body.Width, 0.75f);
        Add(b, new Rectangle(x + 2 * (third + 6), footer, third, 42), "Show pictures: " + OnOff(Config.ShowPictures), () => Config.ShowPictures = !Config.ShowPictures);

        var area = new Rectangle(body.X, y, body.Width, footer - y - 36);
        if (_browsing) DrawBrowse(b, area);
        else if (_showPlaced) DrawPlaced(b, area, placed);
        else DrawMyPictures(b, area);
    }

    /// <summary>Pictures from the desktop, Downloads and Pictures folders, newest first.</summary>
    void DrawBrowse(SpriteBatch b, Rectangle area)
    {
        if (!_browseAllowed)
        {
            Text(b, "This lists pictures from your Desktop, Downloads and Pictures folders.", area.X + 4, area.Y + 4, null, area.Width);
            Text(b, "If you are live, your viewers will see them.", area.X + 4, area.Y + 36, T.Accent, area.Width);
            Add(b, new Rectangle(area.X + 4, area.Y + 84, 340, 46), "SHOW MY PICTURES", () => { _browseAllowed = true; _onPc = PicturesOnThisPc(); _scroll = 0; }, true);
            return;
        }
        if (_onPc.Count == 0)
        {
            Text(b, "No pictures found in those folders.", area.X + 4, area.Y + 4, T.Faded, area.Width);
            return;
        }
        const int columns = 5, cellHeight = 132;
        int cell = area.Width / columns;
        int rows = Math.Max(1, (area.Height - 26) / cellHeight);
        int lines = (_onPc.Count + columns - 1) / columns;
        _scroll = Math.Clamp(_scroll, 0, Math.Max(0, lines - rows));
        for (int i = 0; i < rows * columns; i++)
        {
            int index = _scroll * columns + i;
            if (index >= _onPc.Count) break;
            var path = _onPc[index];
            var box = new Rectangle(area.X + i % columns * cell, area.Y + i / columns * cellHeight, cell - 8, cellHeight - 8);
            bool hover = box.Contains(Game1.getMouseX(), Game1.getMouseY());
            ValleyFinder.Draw.Rect(b, box, hover ? Color.Lerp(T.Soft, T.Accent, 0.4f) : T.Soft);
            DrawThumb(b, _mod.Pictures.Preview(path), new Rectangle(box.X + 8, box.Y + 6, box.Width - 16, box.Height - 36));
            Text(b, Path.GetFileName(path), box.X + 6, box.Bottom - 24, T.Faded, box.Width - 10, 0.65f);
            _buttons.Add((box, () => Bring(path)));
        }
        Text(b, $"Click one to add it. {_onPc.Count} found, mouse wheel scrolls.", area.X, area.Bottom - 22, T.Faded, area.Width, 0.7f);
    }

    /// <summary>Whether the Pictures tab is the one showing.</summary>
    internal bool OnPictures => _tab == Tab.Pictures;

    /// <summary>Show a picture that has just been added.</summary>
    internal void Added(string name)
    {
        _files = _mod.Pictures.Files();
        _file = name;
        _showPlaced = _browsing = false;
        _scroll = Math.Max(0, _files.IndexOf(name) - 3);
    }

    void Bring(string path)
    {
        var name = _mod.Pictures.Import(path);
        if (name == null) { Game1.playSound("cancel"); return; }
        _files = _mod.Pictures.Files();
        _file = name;
        _browsing = false;
        _scroll = Math.Max(0, _files.IndexOf(name) - 3);
        Game1.playSound("coin");
    }

    // ---------------------------------------------------------------- boosts

    static BoostPage _boostPage = BoostPage.Body;
    string _boostNote = "";

    void Note(bool worked, string yes, string no)
    {
        _boostNote = worked ? yes : no;
        Game1.playSound(worked ? "reward" : "cancel");
    }

    void DrawBoosts(SpriteBatch b, Rectangle body)
    {
        int x = body.X + 4, y = body.Y;
        if (!StardewModdingAPI.Context.IsWorldReady) return;
        if (!Config.BoostsEnabled)
        {
            Text(b, "Boosts make your farmer stronger: more energy, health, space, skills and abilities.", x, y, null, body.Width);
            Text(b, "Bigger numbers, money and levels are saved with your game when you sleep.", x, y + 34, T.Accent, body.Width);
            Add(b, new Rectangle(x, y + 84, 340, 46), "TURN ON BOOSTS", () => { Config.BoostsEnabled = true; _mod.SaveConfig(); }, true);
            return;
        }

        string[] names = { "Health & energy", "Backpack", "Money", "Spawner", "Skills", "Abilities" };
        int each = (body.Width - 38) / names.Length;
        for (int i = 0; i < names.Length; i++)
        {
            var page = (BoostPage)i;
            Add(b, new Rectangle(x + i * (each + 6), y, each, 44), names[i], () => { _boostPage = page; _boostNote = ""; _scroll = 0; }, _boostPage == page);
        }
        y += 60;

        if (_boostPage == BoostPage.Body) DrawBodyBoosts(b, body, y);
        else if (_boostPage == BoostPage.Backpack) DrawBackpackBoosts(b, body, y);
        else if (_boostPage == BoostPage.Money) DrawMoneyBoosts(b, body, y);
        else if (_boostPage == BoostPage.Spawner) DrawSpawner(b, body, y);
        else if (_boostPage == BoostPage.Skills) DrawSkillBoosts(b, body, y);
        else DrawAbilityBoosts(b, body, y);

        Text(b, _boostNote, x, body.Bottom - 78, T.Accent, body.Width, 0.85f);
        int half = (body.Width - 14) / 2;
        Add(b, new Rectangle(x, body.Bottom - 44, half, 42), "Turn boosts off", () =>
        {
            Config.BoostsEnabled = false;
            _mod.Boosts.Update();
            _mod.SaveConfig();
        });
        Add(b, new Rectangle(x + half + 6, body.Bottom - 44, half, 42), "Refill energy and health", () => { _mod.Boosts.Refill(); Note(true, "Topped up.", ""); });
    }

    void DrawBodyBoosts(SpriteBatch b, Rectangle body, int y)
    {
        int x = body.X + 4;
        int half = (body.Width - 14) / 2;
        var boosts = _mod.Boosts;
        var me = Game1.player;
        Text(b, $"Energy: {(int)me.Stamina} / {me.MaxStamina}   (+{boosts.AddedEnergy} from here)", x, y, null, half);
        Text(b, $"Health: {me.health} / {me.maxHealth}   (+{boosts.AddedHealth} from here)", x + half + 6, y, null, half);
        y += 38;
        Add(b, new Rectangle(x, y, half, 48), $"+{Boosts.EnergyStep} max energy", () =>
            Note(boosts.MoreEnergy(), "More energy!", $"That's the limit (+{Boosts.EnergyLimit})."), false, true);
        Add(b, new Rectangle(x + half + 6, y, half, 48), $"+{Boosts.HealthStep} max health", () =>
            Note(boosts.MoreHealth(), "More health!", $"That's the limit (+{Boosts.HealthLimit})."));
        y += 58;
        Add(b, new Rectangle(x, y, half, 42), "Endless energy: " + OnOff(Config.EndlessEnergy), () => Config.EndlessEnergy = !Config.EndlessEnergy, Config.EndlessEnergy);
        Add(b, new Rectangle(x + half + 6, y, half, 42), "Health stays full: " + OnOff(Config.NoDamage), () => Config.NoDamage = !Config.NoDamage, Config.NoDamage);
        y += 52;
        Add(b, new Rectangle(x, y, body.Width - 8, 42), "Take the extra energy and health off again", () => { boosts.UndoExtra(); Note(true, "Back to what you earned in the game.", ""); });
    }

    void DrawBackpackBoosts(SpriteBatch b, Rectangle body, int y)
    {
        int x = body.X + 4;
        var me = Game1.player;
        Text(b, $"Your backpack holds {me.MaxItems} (the game's most is 36).", x, y, null, body.Width);
        y += 36;
        Add(b, new Rectangle(x, y, 420, 46), "+12 backpack spaces", () =>
            Note(_mod.Boosts.BiggerBackpack(), "Bigger backpack!", "Your backpack is already the biggest."), false, me.MaxItems < 36);
        y += 66;
        Text(b, "Extra bags: carry three more chests' worth with you.", x, y, T.Accent, body.Width);
        y += 36;
        int third = (body.Width - 20) / 3;
        for (int i = 1; i <= Boosts.Bags; i++)
        {
            int bag = i;
            Add(b, new Rectangle(x + (i - 1) * (third + 6), y, third, 56), $"Open bag {bag}  ({Boosts.BagCount(bag)}/36)", () =>
            {
                exitThisMenu(false);
                _mod.Boosts.OpenBag(bag);
            }, true);
        }
        y += 70;
        Text(b, "Bag contents are saved when you sleep, and show up under My stuff.", x, y, T.Faded, body.Width, 0.8f);
    }

    // ---------------------------------------------------------------- money

    string _money = "";

    bool BoostTyping(BoostPage page) => _tab == Tab.Boosts && Config.BoostsEnabled && _boostPage == page;

    void GiveMoney(int amount)
    {
        _mod.Boosts.AddMoney(amount);
        Note(true, $"You now have {Game1.player.Money:N0}g.", "");
        Game1.playSound("purchase");
    }

    void AddTypedMoney()
    {
        if (int.TryParse(_money, out int amount) && amount > 0) { GiveMoney(amount); _money = ""; }
        else Note(false, "", "Type a number first.");
    }

    void DrawMoneyBoosts(SpriteBatch b, Rectangle body, int y)
    {
        int x = body.X + 4;
        Text(b, $"You have {Game1.player.Money:N0}g", x, y, T.Accent, body.Width);
        y += 38;
        int quarter = (body.Width - 26) / 4;
        int[] amounts = { 1_000, 10_000, 100_000, 1_000_000 };
        for (int i = 0; i < amounts.Length; i++)
        {
            int amount = amounts[i];
            Add(b, new Rectangle(x + i * (quarter + 6), y, quarter, 54), $"+{amount:N0}g", () => GiveMoney(amount), false);
        }
        y += 74;
        Text(b, "Or type any amount", x, y, T.Faded, body.Width, 0.85f);
        y += 30;
        var box = new Rectangle(x, y, 320, 46);
        ValleyFinder.Draw.Rect(b, box, T.Soft);
        ValleyFinder.Draw.Border(b, box, T.Accent, 2);
        bool caret = Game1.currentGameTime.TotalGameTime.Milliseconds < 500;
        Text(b, _money + (caret ? "|" : ""), box.X + 12, box.Y + 10, null, box.Width - 20);
        Add(b, new Rectangle(box.Right + 12, y, 220, 46), "Add that much", AddTypedMoney, true);
        y += 60;
        Add(b, new Rectangle(x, y, 320, 42), "Take away 10,000g", () => GiveMoney(-10_000));
    }

    // ---------------------------------------------------------------- spawner

    static string _spawnQuery = "";
    static Spawner.Entry _spawnPick;
    static int _spawnAmount = 1;
    static int _spawnQuality;
    List<Spawner.Entry> _spawns;

    void Spawn()
    {
        if (_spawnPick == null) { Note(false, "", "Pick an item first."); return; }
        _boostNote = Spawner.Give(_spawnPick, _spawnAmount, Spawner.Qualities[_spawnQuality].Value);
        Game1.playSound("coin");
    }

    void DrawSpawner(SpriteBatch b, Rectangle body, int y)
    {
        _spawns ??= Spawner.Search(_spawnQuery);
        if (_spawnPick == null || !_spawns.Contains(_spawnPick)) _spawnPick = _spawns.FirstOrDefault();

        var search = new Rectangle(body.X, y, body.Width, 42);
        ValleyFinder.Draw.Rect(b, search, T.Soft);
        ValleyFinder.Draw.Border(b, search, T.Accent, 2);
        bool caret = Game1.currentGameTime.TotalGameTime.Milliseconds < 500;
        if (_spawnQuery.Length == 0) Text(b, "Type the name of anything..." + (caret ? " |" : ""), search.X + 14, search.Y + 8, T.Faded);
        else Text(b, _spawnQuery + (caret ? "|" : ""), search.X + 14, search.Y + 8, null, search.Width - 30);
        y += 50;

        int bottom = body.Bottom - 84;
        int listWidth = (int)(body.Width * 0.52f);
        const int row = 46;
        int visible = Math.Max(1, (bottom - y) / row);
        _scroll = Math.Clamp(_scroll, 0, Math.Max(0, _spawns.Count - visible));
        for (int i = 0; i < visible && i + _scroll < _spawns.Count; i++)
        {
            var entry = _spawns[i + _scroll];
            var box = new Rectangle(body.X, y + i * row, listWidth, row - 4);
            ValleyFinder.Draw.Rect(b, box, entry == _spawnPick ? Color.Lerp(T.Soft, T.Accent, 0.4f) : T.Soft);
            ValleyFinder.Draw.Item(b, entry.Id, new Rectangle(box.X + 8, box.Y + 3, 36, 36));
            Text(b, entry.Name, box.X + 54, box.Y + 8, null, box.Width - 230, 0.85f);
            Text(b, entry.Kind, box.Right - 170, box.Y + 11, T.Faded, 164, 0.65f);
            _buttons.Add((box, () => _spawnPick = entry));
        }
        if (_spawns.Count == 0) Text(b, "Nothing by that name.", body.X + 8, y + 8, T.Faded);

        var side = new Rectangle(body.X + listWidth + 16, y, body.Width - listWidth - 16, bottom - y);
        ValleyFinder.Draw.Rect(b, side, T.Soft);
        if (_spawnPick == null) return;
        ValleyFinder.Draw.Item(b, _spawnPick.Id, new Rectangle(side.X + 12, side.Y + 10, 64, 64));
        Text(b, _spawnPick.Name, side.X + 88, side.Y + 18, T.Accent, side.Width - 96);
        Text(b, _spawnPick.Kind, side.X + 88, side.Y + 48, T.Faded, side.Width - 96, 0.75f);

        int sy = side.Y + 86;
        Add(b, new Rectangle(side.X + 12, sy, side.Width - 24, 40), $"How many: {_spawnAmount}", () =>
            _spawnAmount = Spawner.Amounts[(Array.IndexOf(Spawner.Amounts, _spawnAmount) + 1) % Spawner.Amounts.Length]);
        sy += 46;
        if (_spawnPick.HasQuality)
        {
            Add(b, new Rectangle(side.X + 12, sy, side.Width - 24, 40), "Quality: " + Spawner.Qualities[_spawnQuality].Name,
                () => _spawnQuality = (_spawnQuality + 1) % Spawner.Qualities.Length);
        }
        Add(b, new Rectangle(side.X + 12, side.Bottom - 52, side.Width - 24, 44), "SPAWN IT", Spawn, true);
    }

    void DrawSkillBoosts(SpriteBatch b, Rectangle body, int y)
    {
        int x = body.X + 4;
        for (int skill = 0; skill < Boosts.SkillNames.Length; skill++)
        {
            int which = skill;
            int level = Boosts.SkillLevel(which);
            Text(b, Boosts.SkillNames[which], x, y + 8, null, 150);
            for (int i = 0; i < 10; i++)
                ValleyFinder.Draw.Rect(b, new Rectangle(x + 170 + i * 30, y + 8, 24, 24), i < level ? T.Accent : T.Soft);
            Text(b, level.ToString(), x + 486, y + 8);
            Add(b, new Rectangle(body.Right - 330, y, 160, 40), "+1 level", () =>
                Note(_mod.Boosts.LevelUp(which), $"{Boosts.SkillNames[which]} is now {Boosts.SkillLevel(which)}.", "Already at 10."), false, level < 10);
            Add(b, new Rectangle(body.Right - 164, y, 160, 40), "Max", () =>
            {
                bool any = false;
                while (_mod.Boosts.LevelUp(which)) any = true;
                Note(any, $"{Boosts.SkillNames[which]} maxed.", "Already at 10.");
            }, false, level < 10);
            y += 46;
        }
        Text(b, "Levels can't be taken back. Recipes and profession choices appear after you sleep.", x, y + 6, T.Faded, body.Width, 0.75f);
    }

    void DrawAbilityBoosts(SpriteBatch b, Rectangle body, int y)
    {
        int x = body.X + 4;
        int half = (body.Width - 14) / 2;
        void Toggle(int column, int row, string label, bool on, Action flip)
            => Add(b, new Rectangle(x + column * (half + 6), y + row * 50, half, 44), $"{label}: {OnOff(on)}", flip, on);
        Toggle(0, 0, "Fast feet", Config.FastFeet, () => Config.FastFeet = !Config.FastFeet);
        Toggle(1, 0, "Big item magnet", Config.BigMagnet, () => Config.BigMagnet = !Config.BigMagnet);
        Toggle(0, 1, "Lucky charm", Config.LuckyCharm, () => Config.LuckyCharm = !Config.LuckyCharm);
        Toggle(1, 1, "Fighter (+50% hit, +10 defence)", Config.Fighter, () => Config.Fighter = !Config.Fighter);
        Toggle(0, 2, "Freeze time", Config.FreezeTime, () => Config.FreezeTime = !Config.FreezeTime);
        Toggle(1, 2, $"Place anywhere ({Config.PlaceAnywhereKey})", _mod.Placing.Active, () =>
        {
            // straight back to the game, where it's used
            exitThisMenu(false);
            _mod.Placing.Toggle();
        });

        void Do(int column, int row, string label, Action action)
            => Add(b, new Rectangle(x + column * (half + 6), y + 168 + row * 50, half, 44), label, action);
        Do(0, 0, "Water all my crops", () => Note(true, $"Watered {_mod.Boosts.WaterCrops()} crops.", ""));
        Do(1, 0, "Pet all my animals", () => Note(true, $"Petted {_mod.Boosts.PetAnimals()} animals.", ""));
        Do(0, 1, "Take me home", () => { exitThisMenu(false); _mod.Boosts.GoHome(); });
    }

    void DrawThumb(SpriteBatch b, Picture picture, Rectangle box)
    {
        if (picture == null)
        {
            ValleyFinder.Draw.Border(b, box, T.Faded, 2);
            return;
        }
        float scale = Math.Min(box.Width / (float)picture.Width, box.Height / (float)picture.Height);
        int w = (int)(picture.Width * scale), h = (int)(picture.Height * scale);
        b.Draw(picture.Frame(), new Rectangle(box.Center.X - w / 2, box.Center.Y - h / 2, w, h), Color.White);
    }

    void DrawMyPictures(SpriteBatch b, Rectangle area)
    {
        if (_files.Count == 0)
        {
            Text(b, "No pictures yet.", area.X + 4, area.Y + 4, T.Accent);
            Text(b, "Press \"Open pictures folder\", drop PNG, JPG or GIF files in,", area.X + 4, area.Y + 40, null, area.Width);
            Text(b, "then press \"Look for new ones\".", area.X + 4, area.Y + 70, null, area.Width);
            return;
        }
        if (_file == null || !_files.Contains(_file)) _file = _files[0];

        int listWidth = (int)(area.Width * 0.45f);
        const int row = 58;
        int visible = Math.Max(1, area.Height / row);
        _scroll = Math.Clamp(_scroll, 0, Math.Max(0, _files.Count - visible));
        for (int i = 0; i < visible && i + _scroll < _files.Count; i++)
        {
            var file = _files[i + _scroll];
            var box = new Rectangle(area.X, area.Y + i * row, listWidth, row - 6);
            ValleyFinder.Draw.Rect(b, box, file == _file ? Color.Lerp(T.Soft, T.Accent, 0.4f) : T.Soft);
            DrawThumb(b, _mod.Pictures.Thumb(file), new Rectangle(box.X + 8, box.Y + 4, 44, 44));
            Text(b, file, box.X + 64, box.Y + 12, null, box.Width - 72, 0.85f);
            _buttons.Add((box, () => _file = file));
        }

        var side = new Rectangle(area.X + listWidth + 16, area.Y, area.Width - listWidth - 16, area.Height);
        ValleyFinder.Draw.Rect(b, side, T.Soft);
        var picture = _mod.Pictures.Get(_file);
        var preview = new Rectangle(side.X + 14, side.Y + 14, side.Width - 28, side.Height - 138);
        DrawThumb(b, picture, preview);
        Text(b, picture != null ? _file + (picture.Animated ? "  (animated)" : "") : _mod.Pictures.Loading(_file) ? "Loading..." : "This file couldn't be opened.",
            side.X + 14, side.Bottom - 116, T.Faded, side.Width - 28, 0.75f);
        if (picture == null) return;
        var chosen = _file;
        Add(b, new Rectangle(side.X + 14, side.Bottom - 90, side.Width - 28, 36), "STICK ON MY SCREEN", () => StartPlacing(chosen, true), true);
        Add(b, new Rectangle(side.X + 14, side.Bottom - 46, side.Width - 28, 36), "PLACE IN THE WORLD", () => StartPlacing(chosen, false), true);
    }

    void DrawPlaced(SpriteBatch b, Rectangle area, List<Placed> placed)
    {
        if (placed.Count == 0)
        {
            Text(b, "Nothing is placed on your screen or in this area yet.", area.X + 4, area.Y + 4, T.Faded, area.Width);
            return;
        }
        const int row = 58;
        int visible = Math.Max(1, area.Height / row);
        _scroll = Math.Clamp(_scroll, 0, Math.Max(0, placed.Count - visible));
        for (int i = 0; i < visible && i + _scroll < placed.Count; i++)
        {
            var item = placed[i + _scroll];
            var box = new Rectangle(area.X, area.Y + i * row, area.Width, row - 6);
            ValleyFinder.Draw.Rect(b, box, T.Soft);
            DrawThumb(b, _mod.Pictures.Thumb(item.File), new Rectangle(box.X + 8, box.Y + 4, 44, 44));
            int words = box.Width - (item.OnScreen ? 520 : 716);
            Text(b, item.File, box.X + 64, box.Y + 2, null, words, 0.85f);
            Text(b, item.OnScreen ? "On your screen" : "In the world, here", box.X + 64, box.Y + 28, T.Faded, words, 0.7f);
            int right = box.Right - 8;
            Add(b, new Rectangle(right - 120, box.Y + 6, 120, 40), "Remove", () => _mod.Pictures.Remove(item));
            Add(b, new Rectangle(right - 248, box.Y + 6, 120, 40), "Move / size", () => StartPlacing(item.File, item.OnScreen, item));
            Add(b, new Rectangle(right - 436, box.Y + 6, 180, 40), $"Solid: {(int)Math.Round(item.Opacity * 100)}%", () =>
            {
                item.Opacity = item.Opacity <= 0.3f ? 1f : (float)Math.Round(item.Opacity - 0.25f, 2);
                _mod.Pictures.Save();
            });
            if (!item.OnScreen)
                Add(b, new Rectangle(right - 624, box.Y + 6, 180, 40), item.Standing ? "Stands up" : "Walk over it", () =>
                {
                    item.Standing = !item.Standing;
                    _mod.Pictures.Save();
                });
        }
    }

    void DrawColours(SpriteBatch b, Rectangle body)
    {
        int x = body.X + 4, y = body.Y;
        int third = (body.Width - 20) / 3;
        void Choose(int column, string label, Paint paint)
            => Add(b, new Rectangle(x + column * (third + 6), y, third, 44), label, () => { _painting = paint; _mix = null; }, _painting == paint);
        Choose(0, "Game menus", Paint.GameMenus);
        Choose(1, "Game HUD", Paint.GameHud);
        Choose(2, "Finder window", Paint.Finder);
        y += 58;

        y = _painting == Paint.Finder ? DrawFinderColours(b, body, y) : DrawGameColours(b, body, y);

        int half = (body.Width - 20) / 2;
        if (y + 42 <= body.Bottom)
        {
            Add(b, new Rectangle(x, y, half, 42), "On-screen Find button: " + OnOff(Config.ShowHudButton), () => Config.ShowHudButton = !Config.ShowHudButton);
            Add(b, new Rectangle(x + half + 10, y, half, 42), "Today box on screen: " + OnOff(Config.ShowTodayWidget), () => Config.ShowTodayWidget = !Config.ShowTodayWidget);
            y += 50;
        }
        if (y + 22 <= body.Bottom)
            Text(b, $"Open key: {Config.OpenMenuKey}    Stop the arrow: {Config.StopTrackingKey}", x, y, T.Faded, body.Width, 0.8f);
    }

    /// <summary>Colours for Stardew's own menus or HUD, with a live sample.</summary>
    int DrawGameColours(SpriteBatch b, Rectangle body, int y)
    {
        bool hud = _painting == Paint.GameHud;
        int x = body.X + 4;
        var saved = hud ? Config.GameHudColour : Config.GameMenuColour;
        Text(b, hud ? "Clock, money, energy and health bars, pop-up messages" : "Menus, dialogue boxes, tooltips and the toolbar",
            x, y, T.Accent, body.Width);
        y += 32;
        int w = body.Width / 4;
        for (int i = 0; i < GameColours.Length; i++)
        {
            var (name, hex) = GameColours[i];
            var box = new Rectangle(x + (i % 4) * w, y + (i / 4) * 48, w - 10, 42);
            Add(b, box, "   " + name, () => _mod.SetGameColour(hud, hex), string.Equals(saved, hex, StringComparison.OrdinalIgnoreCase));
            ValleyFinder.Draw.Rect(b, new Rectangle(box.X + 8, box.Y + 11, 20, 20), Theme.Parse(hex, new Color(177, 78, 5)));
        }
        y += 106;

        Text(b, "Or mix your own (drag the bars, let go to apply)", x, y, T.Accent, body.Width);
        y += 32;
        var colour = _mix ?? GameTint.Choice(saved) ?? new Color(177, 78, 5);
        int sliderWidth = body.Width * 6 / 10;
        DrawBars(b, 0, colour, x, y, sliderWidth);

        // a live sample drawn from the game's own sprites, so it shows the real result
        var sample = new Rectangle(x + sliderWidth + 30, y - 4, body.Width - sliderWidth - 40, 108);
        if (hud)
        {
            b.Draw(Game1.mouseCursors, new Vector2(sample.X, sample.Y), new Rectangle(333, 431, 71, 43), Color.White, 0f, Vector2.Zero, 2.5f, SpriteEffects.None, 1f);
            b.Draw(Game1.mouseCursors, new Vector2(sample.X + 190, sample.Y), new Rectangle(256, 408, 12, 56), Color.White, 0f, Vector2.Zero, 2f, SpriteEffects.None, 1f);
        }
        else
        {
            drawTextureBox(b, Game1.menuTexture, new Rectangle(0, 256, 60, 60), sample.X, sample.Y, Math.Min(300, sample.Width), sample.Height, Color.White, 1f, false);
            b.DrawString(Game1.smallFont, "Sample box", new Vector2(sample.X + 24, sample.Y + 40), Game1.textColor);
        }
        return y + 118;
    }

    /// <summary>Red, green and blue bars for one colour.</summary>
    void DrawBars(SpriteBatch b, int slot, Color colour, int x, int y, int width)
    {
        int[] values = { colour.R, colour.G, colour.B };
        Color[] bar = { new(220, 70, 70), new(70, 190, 90), new(80, 130, 230) };
        for (int ch = 0; ch < 3; ch++)
        {
            var track = new Rectangle(x, y + ch * 34, width, 20);
            ValleyFinder.Draw.Rect(b, track, T.Soft);
            ValleyFinder.Draw.Rect(b, new Rectangle(track.X, track.Y, track.Width * values[ch] / 255, track.Height), bar[ch]);
            ValleyFinder.Draw.Border(b, track, T.Faded, 2);
            ValleyFinder.Draw.Rect(b, new Rectangle(track.X + (track.Width - 8) * values[ch] / 255, track.Y - 4, 8, track.Height + 8), T.Text);
            _sliders.Add((new Rectangle(track.X, track.Y - 6, track.Width, track.Height + 12), slot, ch));
        }
    }

    int DrawFinderColours(SpriteBatch b, Rectangle body, int y)
    {
        int x = body.X + 4;
        int w = body.Width / 4;
        for (int i = 0; i < Theme.Presets.Length; i++)
        {
            var preset = Theme.Presets[i];
            var box = new Rectangle(x + (i % 4) * w, y + (i / 4) * 48, w - 10, 42);
            Add(b, box, "   " + preset.Name, () => _mod.UsePreset(preset.Name), Config.Theme == preset.Name);
            ValleyFinder.Draw.Rect(b, new Rectangle(box.X + 8, box.Y + 11, 20, 20), Theme.Parse(preset.Accent, Color.White));
            ValleyFinder.Draw.Border(b, new Rectangle(box.X + 8, box.Y + 11, 20, 20), Theme.Parse(preset.Panel, Color.Black), 4);
        }
        y += 104;

        Text(b, "Or mix your own (drag the bars)", x, y, T.Accent);
        y += 30;
        string[] names = { "Background", "Highlight", "Text" };
        Color[] colours = { T.Panel, T.Accent, T.Text };
        int column = body.Width / 3;
        for (int c = 0; c < 3; c++)
        {
            int cx = x + c * column;
            Text(b, names[c], cx, y);
            var swatch = new Rectangle(cx + column - 70, y, 44, 26);
            ValleyFinder.Draw.Rect(b, swatch, colours[c]);
            ValleyFinder.Draw.Border(b, swatch, T.Faded, 2);
            DrawBars(b, c, colours[c], cx, y + 38, column - 26);
        }
        return y + 146;
    }

    void Slide(int mouseX)
    {
        if (_dragging == null) return;
        var (slot, channel) = _dragging.Value;
        var slider = _sliders.FirstOrDefault(s => s.Colour == slot && s.Channel == channel);
        if (slider.Box.Width == 0) return;
        int value = Math.Clamp((mouseX - slider.Box.X) * 255 / slider.Box.Width, 0, 255);
        Color With(Color c) => new(channel == 0 ? value : c.R, channel == 1 ? value : c.G, channel == 2 ? value : c.B);

        if (_painting == Paint.Finder)
            _mod.SetColour(slot, With(slot == 0 ? T.Panel : slot == 1 ? T.Accent : T.Text));
        else
        {
            var saved = _painting == Paint.GameHud ? Config.GameHudColour : Config.GameMenuColour;
            _mix = With(_mix ?? GameTint.Choice(saved) ?? new Color(177, 78, 5));
        }
    }
}
