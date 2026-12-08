using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using StardewValley;
using StardewValley.Menus;

namespace ValleyFinder;

public enum Tab { People, Items, Ready, Places, HowTo, Today, Twitch, Pictures, Colours }

public enum Paint { GameMenus, GameHud, Finder }

/// <summary>The in-game window. Drawn with flat shapes so every part follows the chosen colours.</summary>
public class FinderMenu : IClickableMenu, IKeyboardSubscriber
{
    static readonly (Tab Tab, string Label)[] Tabs =
    {
        (Tab.People, "People"), (Tab.Items, "My stuff"), (Tab.Ready, "Ready"), (Tab.Places, "Places"),
        (Tab.HowTo, "How to get"), (Tab.Today, "Today"), (Tab.Twitch, "Twitch"), (Tab.Pictures, "Pictures"), (Tab.Colours, "Colours")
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
        if (key == Keys.Escape) { exitThisMenu(); return; }
        if (key == Keys.Enter)
        {
            if (_tab == Tab.Twitch && _typingChannel) Connect();
            else if (_selected?.CanTrack == true) Go(_selected);
        }
    }

    // ---------------------------------------------------------------- mouse

    public override void receiveLeftClick(int x, int y, bool playSound = true)
    {
        if (!new Rectangle(xPositionOnScreen, yPositionOnScreen, width, height).Contains(x, y)) { exitThisMenu(); return; }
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
    static bool Free(Tab tab) => tab is Tab.Twitch or Tab.Pictures or Tab.Colours;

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
        else if (_tab == Tab.Colours) DrawColours(b, body);
        else if (_tab == Tab.Pictures) DrawPictures(b, body);
        else if (_tab == Tab.Today) DrawToday(b, body);
        else DrawSearch(b, body);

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
        Add(b, new Rectangle(x, y, half, 44), "My pictures", () => { _showPlaced = false; _scroll = 0; }, !_showPlaced);
        Add(b, new Rectangle(x + half + 6, y, half, 44), $"Placed here ({placed.Count})", () => { _showPlaced = true; _scroll = 0; }, _showPlaced);
        y += 56;

        int footer = body.Bottom - 44;
        int third = (body.Width - 20) / 3;
        Add(b, new Rectangle(x, footer, third, 42), "Open pictures folder", OpenPicturesFolder);
        Add(b, new Rectangle(x + third + 6, footer, third, 42), "Look for new ones", () => _files = _mod.Pictures.Files());
        Add(b, new Rectangle(x + 2 * (third + 6), footer, third, 42), "Show pictures: " + OnOff(Config.ShowPictures), () => Config.ShowPictures = !Config.ShowPictures);

        var area = new Rectangle(body.X, y, body.Width, footer - y - 10);
        if (_showPlaced) DrawPlaced(b, area, placed);
        else DrawMyPictures(b, area);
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
        Text(b, picture == null ? "This file couldn't be opened." : _file + (picture.Animated ? "  (animated)" : ""),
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
