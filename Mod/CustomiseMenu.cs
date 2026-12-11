using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using StardewValley;
using StardewValley.Menus;

namespace ValleyFinder;

public enum CustomPage { Colours, Screen, Map, Farm, World, Friends }

/// <summary>The Customise tab: colours, screen, map painter, farmer and farm, world, and playing together.</summary>
public partial class FinderMenu
{
    static CustomPage _customPage;
    string _customNote = "";
    bool _showCode;
    // which name box is being typed in, and what is in each
    int _nameBox = -1;
    readonly string[] _names = new string[3];
    static readonly string[] NameLabels = { "Your name", "Farm name", "Favourite thing" };

    bool NamingFarm => _tab == Tab.Colours && _customPage == CustomPage.Farm && _nameBox >= 0;

    void DrawCustomise(SpriteBatch b, Rectangle body)
    {
        if (!StardewModdingAPI.Context.IsWorldReady) return;
        int x = body.X + 4, y = body.Y;
        string[] labels = { "Colours", "Screen", "Map painter", "Me & farm", "World", "Play together" };
        int each = (body.Width - 38) / labels.Length;
        for (int i = 0; i < labels.Length; i++)
        {
            var page = (CustomPage)i;
            Add(b, new Rectangle(x + i * (each + 6), y, each, 44), labels[i], () => { _customPage = page; _customNote = ""; _nameBox = -1; _mix = null; }, _customPage == page);
        }
        var rest = new Rectangle(body.X, y + 54, body.Width, body.Height - 54);

        if (_customPage == CustomPage.Colours) DrawColours(b, rest);
        else if (_customPage == CustomPage.Screen) DrawScreenPage(b, rest);
        else if (_customPage == CustomPage.Map) DrawMapPage(b, rest);
        else if (_customPage == CustomPage.Farm) DrawFarmPage(b, rest);
        else if (_customPage == CustomPage.World) DrawWorldPage(b, rest);
        else DrawFriendsPage(b, rest);

        Text(b, _customNote, x, body.Bottom - 24, T.Accent, body.Width, 0.8f);
    }

    void Say(string note, bool good = true)
    {
        _customNote = note;
        Game1.playSound(good ? "smallSelect" : "cancel");
    }

    /// <summary>A heading and a row of choices, one of them lit. Returns the space used.</summary>
    int Choices(SpriteBatch b, Rectangle body, int y, string heading, IReadOnlyList<string> names, int chosen, Action<int> choose, int perRow = 7)
    {
        Text(b, heading, body.X + 4, y, T.Accent, body.Width, 0.85f);
        int wide = (body.Width - 8 - (perRow - 1) * 6) / perRow;
        for (int i = 0; i < names.Count; i++)
        {
            int which = i;
            Add(b, new Rectangle(body.X + 4 + i % perRow * (wide + 6), y + 28 + i / perRow * 44, wide, 40), names[i], () => choose(which), chosen == which);
        }
        return 28 + (names.Count + perRow - 1) / perRow * 44 + 8;
    }

    /// <summary>"Zoom  [Less] 100% [More]".</summary>
    void Stepper(SpriteBatch b, int x, int y, int width, string label, float value, Action<float> change)
    {
        Text(b, $"{label}: {value * 100:0}%", x, y + 8, null, width - 250);
        Add(b, new Rectangle(x + width - 240, y, 115, 40), "Smaller", () => change(-0.05f));
        Add(b, new Rectangle(x + width - 119, y, 115, 40), "Bigger", () => change(0.05f));
    }

    void DrawScreenPage(SpriteBatch b, Rectangle body)
    {
        int y = body.Y, half = (body.Width - 14) / 2;
        Stepper(b, body.X + 4, y, half, "Game zoom", Game1.options.desiredBaseZoomLevel, ValleyFinder.Customise.Zoom);
        Stepper(b, body.X + 10 + half, y, half, "Menu size", Game1.options.desiredUIScale, ValleyFinder.Customise.ScaleInterface);
        y += 52;
        y += Choices(b, body, y, "Game text colour", ValleyFinder.Customise.TextColours.Select(c => c.Name).ToList(),
            Array.FindIndex(ValleyFinder.Customise.TextColours, c => c.Hex == Config.GameTextColour),
            i => Config.GameTextColour = ValleyFinder.Customise.TextColours[i].Hex);
        y += Choices(b, body, y, "Screen filter", ValleyFinder.Customise.Filters.Select(f => f.Name).ToList(), Config.ScreenFilter, i => Config.ScreenFilter = i);
        y += Choices(b, body, y, "Water colour", ValleyFinder.Customise.WaterColours.Select(c => c.Name).ToList(),
            Array.FindIndex(ValleyFinder.Customise.WaterColours, c => c.Hex == Config.WaterColour),
            i => Config.WaterColour = ValleyFinder.Customise.WaterColours[i].Hex);
        Add(b, new Rectangle(body.X + 4, y, half, 42), "Hide the whole HUD: " + OnOff(Config.HideHud), () => Config.HideHud = !Config.HideHud, Config.HideHud);
        Text(b, $"The menu still opens with {Config.OpenMenuKey}, and the quick wheel with {Config.WheelKey}.", body.X + half + 16, y + 10, T.Faded, half - 12, 0.8f);
    }

    void DrawMapPage(SpriteBatch b, Rectangle body)
    {
        int x = body.X + 4, y = body.Y;
        var painter = _mod.Painter;
        Text(b, "Repaint any map: copy a square from anywhere and stamp it wherever you like.", x, y, null, body.Width);
        y += 36;
        foreach (var line in new[]
        {
            "Right click: copy the square under the mouse",
            "Left click (or hold and drag): paint it",
            "Middle click or Delete: rub out the scenery on a square",
            $"Z: undo     {Config.PainterKey}: stop painting"
        })
        {
            Text(b, line, x + 14, y, T.Faded, body.Width - 20, 0.85f);
            y += 28;
        }
        y += 12;
        Add(b, new Rectangle(x, y, body.Width - 8, 50), "START PAINTING", () => { exitThisMenu(false); painter.Toggle(); }, true);
        y += 62;
        int count = MapPainter.Count(Game1.currentLocation);
        Add(b, new Rectangle(x, y, body.Width - 8, 42), $"Put this map back how it was ({count} squares painted here)",
            () => { painter.Clear(); Say("This map is back to normal."); }, false, count > 0);
        y += 54;
        Text(b, "Painted walls block you and rubbed-out ones don't. The game's own water, doors and warps stay where they are.", x, y, T.Faded, body.Width, 0.75f);
        Text(b, "Changes are kept when you sleep. Friends need this mod to see them.", x, y + 26, T.Faded, body.Width, 0.75f);
    }

    void DrawFarmPage(SpriteBatch b, Rectangle body)
    {
        int x = body.X + 4, y = body.Y, half = (body.Width - 14) / 2;
        var me = Game1.player;
        string[] current = { me.Name, me.farmName.Value, me.favoriteThing.Value };
        bool caret = Game1.currentGameTime.TotalGameTime.Milliseconds < 500;
        for (int i = 0; i < 3; i++)
        {
            int which = i;
            _names[i] ??= current[i];
            Text(b, NameLabels[i], x, y + 9, null, 200);
            var box = new Rectangle(x + 210, y, body.Width - 220, 40);
            ValleyFinder.Draw.Rect(b, box, T.Soft);
            ValleyFinder.Draw.Border(b, box, _nameBox == i ? T.Accent : T.Faded, 2);
            Text(b, _names[i] + (_nameBox == i && caret ? "|" : ""), box.X + 12, box.Y + 8, null, box.Width - 20);
            _buttons.Add((box, () => _nameBox = which));
            y += 46;
        }
        Add(b, new Rectangle(x, y, body.Width - 8, 42), "Save these names", SaveNames, true);
        y += 54;

        void Pair(string first, Action one, string second, Action two)
        {
            Add(b, new Rectangle(x, y, half, 44), first, one);
            Add(b, new Rectangle(x + half + 6, y, half, 44), second, two);
            y += 50;
        }
        Pair("Change how I look", () => Show(new CharacterCustomization(CharacterCustomization.Source.Wizard)),
            "Dye my clothes", () => Show(new DyeMenu()));
        Pair("Furniture catalogue (free)", () => Shop("Furniture Catalogue"),
            "Wallpaper and floor catalogue (free)", () => Shop("Catalogue"));
        Pair("Move or paint my buildings", () => Show(new CarpenterMenu("Robin")),
            "Pictures on my screen or map", () => Open(Tab.Pictures));
        Text(b, "Building something new still costs money and materials; moving and painting are free.", x, y + 2, T.Faded, body.Width, 0.75f);
    }

    void Show(IClickableMenu menu)
    {
        exitThisMenu(false);
        Game1.activeClickableMenu = menu;
    }

    void Shop(string id)
    {
        exitThisMenu(false);
        Utility.TryOpenShopMenu(id, ownerName: null);
    }

    void SaveNames()
    {
        var clean = _names.Select(n => (n ?? "").Trim()).ToArray();
        if (clean.Any(n => n == "")) { Say("Names can't be empty.", false); return; }
        var me = Game1.player;
        me.Name = clean[0];
        me.displayName = clean[0];
        me.farmName.Value = clean[1];
        me.favoriteThing.Value = clean[2];
        _nameBox = -1;
        Say("Saved. It's kept when you sleep.");
    }

    void MoveClock(int target)
    {
        var problem = ValleyFinder.Customise.SetTime(target);
        if (problem != null) Say(problem, false);
        else Say($"It's now {Game1.getTimeOfDayString(Game1.timeOfDay)}.");
    }

    int DrawClock(SpriteBatch b, Rectangle body, int y)
    {
        int x = body.X + 4, start = y;
        Text(b, $"Time of day: {Game1.getTimeOfDayString(Game1.timeOfDay)}", x, y, T.Accent, body.Width);
        y += 30;

        var steps = new (string Label, int Minutes)[] { ("1 hour back", -60), ("10 mins back", -10), ("10 mins on", 10), ("1 hour on", 60) };
        int quarter = (body.Width - 8 - 18) / 4;
        for (int i = 0; i < steps.Length; i++)
        {
            int minutes = steps[i].Minutes;
            Add(b, new Rectangle(x + i * (quarter + 6), y, quarter, 40), steps[i].Label,
                () => MoveClock(ValleyFinder.Customise.Shift(Game1.timeOfDay, minutes)));
        }
        y += 44;

        var times = new (string Label, int Time)[] { ("6am", 600), ("9am", 900), ("Noon", 1200), ("3pm", 1500), ("6pm", 1800), ("10pm", 2200), ("Midnight", 2400) };
        int seventh = (body.Width - 8 - 36) / 7;
        for (int i = 0; i < times.Length; i++)
        {
            int time = times[i].Time;
            Add(b, new Rectangle(x + i * (seventh + 6), y, seventh, 40), times[i].Label, () => MoveClock(time), Game1.timeOfDay == time);
        }
        y += 44;

        Add(b, new Rectangle(x, y, (body.Width - 14) / 2, 40), "Stop the clock: " + OnOff(Config.StopClock), () => Config.StopClock = !Config.StopClock, Config.StopClock);
        y += 48;
        return y - start;
    }

    void DrawWorldPage(SpriteBatch b, Rectangle body)
    {
        int y = body.Y;
        y += DrawClock(b, body, y);
        y += Choices(b, body, y, "How fast the day goes", ValleyFinder.Customise.DaySpeeds.Select(d => d.Name).ToList(), Config.DaySpeed, i => Config.DaySpeed = i, 4);
        var tomorrow = Game1.netWorldState.Value.WeatherForTomorrow;
        y += Choices(b, body, y, "Tomorrow's weather (festivals and the first of a season stay as they are)",
            ValleyFinder.Customise.Weathers.Select(w => w.Name).ToList(),
            Array.FindIndex(ValleyFinder.Customise.Weathers, w => w.Value == tomorrow),
            i =>
            {
                if (!Game1.IsMasterGame) { Say("Only the farm's owner can choose the weather.", false); return; }
                ValleyFinder.Customise.SetWeather(ValleyFinder.Customise.Weathers[i].Value);
            }, 5);
        Choices(b, body, y, "Play some music now (it changes back when you move somewhere else)", ValleyFinder.Customise.Songs.Select(s => s.Name).ToList(), -1,
            i => Game1.changeMusicTrack(ValleyFinder.Customise.Songs[i].Cue), 5);
    }

    void DrawFriendsPage(SpriteBatch b, Rectangle body)
    {
        int x = body.X + 4, y = body.Y, half = (body.Width - 14) / 2;
        if (Game1.IsClient)
        {
            Text(b, "You're visiting someone else's farm, so they run it.", x, y, null, body.Width);
            return;
        }
        if (!Hosting.Open)
        {
            Text(b, "Open this farm so friends can join you. It stays open while your game is running.", x, y, null, body.Width);
            Add(b, new Rectangle(x, y + 40, body.Width - 8, 52), "OPEN MY FARM TO FRIENDS", () => Say(Hosting.Start() ?? "Your farm is open."), true);
            y += 108;
        }
        else
        {
            Text(b, "Your farm is open. To close it, go back to the title screen.", x, y, T.Accent, body.Width);
            y += 36;
            var code = Hosting.InviteCode;
            Text(b, "Invite code: " + (code == null ? "waiting for Steam / GOG..." : _showCode ? code : "hidden"), x, y + 9, null, half);
            Add(b, new Rectangle(x + half + 6, y, half / 2 - 3, 40), "Copy code", () => Say(DesktopClipboard.SetText(Hosting.InviteCode) ? "Code copied. Paste it to your friend." : "Couldn't copy it.", true), false, code != null);
            Add(b, new Rectangle(x + half + 9 + half / 2, y, half / 2 - 3, 40), _showCode ? "Hide" : "Show", () => _showCode = !_showCode, _showCode);
            y += 46;
            Text(b, "Same house? Join by address: " + (_showCode ? Hosting.LocalAddresses() : "press Show"), x, y, T.Faded, body.Width, 0.85f);
            y += 32;
            Add(b, new Rectangle(x, y, half, 42), "Who can join: " + (Hosting.FriendsOnly ? "Steam friends" : "invite code only"),
                () => Hosting.SetFriendsOnly(!Hosting.FriendsOnly));
            Text(b, "Here now: " + string.Join(", ", Hosting.Players()), x + half + 16, y + 10, null, half - 12, 0.85f);
            y += 52;
        }
        int cabins = Hosting.Cabins;
        Add(b, new Rectangle(x, y, half, 44), "Add a free cabin", () =>
        {
            var problem = Hosting.AddCabin();
            Say(problem ?? "Cabin built on your farm. Move it with Me & farm.", problem == null);
        }, false, cabins < Hosting.CabinLimit);
        Text(b, $"Cabins: {cabins}. Each friend needs one.", x + half + 16, y + 11, null, half - 12, 0.85f);
        y += 58;
        foreach (var line in new[]
        {
            "Your friend: start Stardew, choose Co-op, then Join, and enter your invite code.",
            "Keep the code off your stream: anyone who has it can join.",
            "Friends should have the same mods as you. Windows may ask to let the game use the network."
        })
        {
            Text(b, line, x, y, T.Faded, body.Width, 0.75f);
            y += 26;
        }
    }
}
