using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using StardewValley;

namespace ValleyFinder;

public enum MagicPage { Items, Ride, Pets, Be, Size, People, Play, Build, Cook }

/// <summary>The Magic tab: the item maker, the mounts, and the pet and butler.</summary>
public partial class FinderMenu
{
    static MagicPage _magicPage;
    static string _relicName = "", _relicClick = "";
    static int _look;
    static readonly HashSet<string> _powers = new();
    string _magicNote = "";

    bool NamingItem => _tab == Tab.Magic && _magicPage == MagicPage.Items;

    void MakeRelic()
    {
        if (_powers.Count == 0 && _relicClick == "")
        {
            _magicNote = "Pick at least one power first.";
            Game1.playSound("cancel");
            return;
        }
        var item = Relics.Create(_relicName, Relics.Looks[_look], _powers, _relicClick);
        Relics.Give(item);
        _magicNote = $"Made {item.DisplayName}. It's in your backpack.";
        Game1.playSound("reward");
    }

    void DrawMagic(SpriteBatch b, Rectangle body)
    {
        if (!StardewModdingAPI.Context.IsWorldReady) return;
        int x = body.X + 4, y = body.Y;
        string[] names = { "Item maker", "Ride anything", "Pets & butler", "Be & wear", "Resize", "People", "Plant & play", "Build", "Cook" };
        // five on the first row, four on the second
        for (int i = 0; i < names.Length; i++)
        {
            var page = (MagicPage)i;
            int row = i < 5 ? 0 : 1, count = row == 0 ? 5 : 4, column = row == 0 ? i : i - 5;
            int each = (body.Width - 8 - (count - 1) * 6) / count;
            Add(b, new Rectangle(x + column * (each + 6), y + row * 40, each, 36), names[i],
                () => { _magicPage = page; _magicNote = ""; _scroll = 0; }, _magicPage == page);
        }
        y += 86;

        if (_magicPage == MagicPage.Items) DrawItemMaker(b, body, y);
        else if (_magicPage == MagicPage.Ride) DrawRide(b, body, y);
        else if (_magicPage == MagicPage.Pets) DrawPets(b, body, y);
        else if (_magicPage == MagicPage.Be) DrawBe(b, body, y);
        else if (_magicPage == MagicPage.Size) DrawSize(b, body, y);
        else if (_magicPage == MagicPage.People) DrawPeople(b, body, y);
        else if (_magicPage == MagicPage.Play) DrawPlay(b, body, y);
        else if (_magicPage == MagicPage.Build) DrawBuild(b, body, y);
        else DrawCook(b, body, y);

        Text(b, _magicNote, x, body.Bottom - 26, T.Accent, body.Width, 0.8f);
    }

    void DrawItemMaker(SpriteBatch b, Rectangle body, int y)
    {
        int x = body.X + 4, half = (body.Width - 14) / 2;
        var box = new Rectangle(x, y, half, 48);
        ValleyFinder.Draw.Rect(b, box, T.Soft);
        ValleyFinder.Draw.Border(b, box, T.Accent, 2);
        bool caret = Game1.currentGameTime.TotalGameTime.Milliseconds < 500;
        if (_relicName.Length == 0) Text(b, "Type a name for it..." + (caret ? " |" : ""), box.X + 12, box.Y + 11, T.Faded, box.Width - 20);
        else Text(b, _relicName + (caret ? "|" : ""), box.X + 12, box.Y + 11, null, box.Width - 20);

        int right = x + half + 6;
        Add(b, new Rectangle(right, y, 90, 48), "Back", () => _look = (_look + Relics.Looks.Length - 1) % Relics.Looks.Length);
        ValleyFinder.Draw.Rect(b, new Rectangle(right + 96, y, 56, 48), T.Soft);
        ValleyFinder.Draw.Item(b, Relics.Looks[_look], new Rectangle(right + 104, y + 4, 40, 40));
        Add(b, new Rectangle(right + 158, y, 90, 48), "Next", () => _look = (_look + 1) % Relics.Looks.Length);
        Text(b, ItemRegistry.GetDataOrErrorItem(Relics.Looks[_look]).DisplayName, right + 258, y + 11, T.Faded, half - 258, 0.85f);
        y += 58;

        Text(b, "Powers while you carry it (pick as many as you like)", x, y, T.Accent, body.Width, 0.85f);
        y += 28;
        for (int i = 0; i < Relics.Passive.Length; i++)
        {
            var (id, name) = Relics.Passive[i];
            bool on = _powers.Contains(id);
            Add(b, new Rectangle(x + i % 2 * (half + 6), y + i / 2 * 38, half, 34), name + (on ? ": ON" : ""), () =>
            {
                if (!_powers.Remove(id)) _powers.Add(id);
            }, on);
        }
        y += (Relics.Passive.Length + 1) / 2 * 38 + 6;

        var click = Relics.Clicks.First(c => c.Id == _relicClick);
        Add(b, new Rectangle(x, y, body.Width - 8, 42), "Left click power: " + click.Name + (click.Id == "" ? "" : $"  ({click.How})"), () =>
        {
            int next = (Array.FindIndex(Relics.Clicks, c => c.Id == _relicClick) + 1) % Relics.Clicks.Length;
            _relicClick = Relics.Clicks[next].Id;
        }, click.Id != "");
        y += 50;
        Add(b, new Rectangle(x, y, body.Width - 8, 48), "MAKE IT", MakeRelic, true);
        y += 54;
    }

    /// <summary>A grid of animals to choose from. Returns the height used.</summary>
    int DrawAnimals(SpriteBatch b, Rectangle body, int y, string firstLabel, string chosen, Action<string> choose)
    {
        var kinds = new List<CritterKind> { null };
        kinds.AddRange(Critters.All);
        const int columns = 4, row = 46;
        int visible = Math.Max(1, (body.Bottom - 130 - y) / row);
        int rows = (kinds.Count + columns - 1) / columns;
        _scroll = Math.Clamp(_scroll, 0, Math.Max(0, rows - visible));
        int wide = (body.Width - 8 - (columns - 1) * 6) / columns;
        for (int i = _scroll * columns; i < kinds.Count && i < (_scroll + visible) * columns; i++)
        {
            var kind = kinds[i];
            var id = kind?.Id ?? "";
            var box = new Rectangle(body.X + 4 + i % columns * (wide + 6), y + (i / columns - _scroll) * row, wide, row - 4);
            ValleyFinder.Draw.Rect(b, box, id == chosen ? Color.Lerp(T.Soft, T.Accent, 0.55f) : T.Soft);
            if (kind != null) Critters.DrawIcon(b, kind, new Rectangle(box.X + 4, box.Y + 3, 36, 36));
            Text(b, kind?.Name ?? firstLabel, box.X + 46, box.Y + 9, null, box.Width - 52, 0.8f);
            _buttons.Add((box, () => choose(id)));
        }
        return visible * row;
    }

    void DrawRide(SpriteBatch b, Rectangle body, int y)
    {
        var mounts = _mod.Companions;
        y += DrawAnimals(b, body, y, "Horse (normal)", mounts.MountKind, id => mounts.MountKind = id) + 4;
        int x = body.X + 4, half = (body.Width - 14) / 2;
        bool riding = Game1.player.isRidingHorse();
        Add(b, new Rectangle(x, y, half, 48), riding ? "HOP OFF" : "HOP ON", () =>
        {
            if (riding) { exitThisMenu(false); mounts.HopOff(); return; }
            var problem = mounts.HopOn();
            if (problem == null) exitThisMenu(false);
            else { _magicNote = problem; Game1.playSound("cancel"); }
        }, true);
        Text(b, "Also changes how your own horse looks.", x + half + 12, y + 12, T.Faded, half - 12, 0.75f);
        Text(b, "To get off, right click on open ground, the same as a horse.", x, y + 54, T.Faded, body.Width, 0.75f);
    }

    void DrawPets(SpriteBatch b, Rectangle body, int y)
    {
        var friends = _mod.Companions;
        Text(b, "Pick a second pet to follow you", body.X + 4, y, T.Accent, body.Width, 0.85f);
        y += 28;
        y += DrawAnimals(b, body, y, "No pet", friends.PetKind, id => friends.PetKind = id) + 4;
        Add(b, new Rectangle(body.X + 4, y, body.Width - 8, 48), "Junimo Butler: " + (friends.ButlerOn ? "ON" : "OFF"), () => friends.ButlerOn = !friends.ButlerOn, friends.ButlerOn);
        Text(b, "The blue Junimo follows you, picks up drops and waters crops close by.", body.X + 4, y + 54, T.Faded, body.Width, 0.75f);
    }
}
