using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using StardewModdingAPI;
using StardewValley;
using StardewValley.Menus;

namespace ValleyFinder;

/// <summary>One thing the quick wheel can do. <paramref name="On"/> says whether a switch is currently on.</summary>
public record Shortcut(string Id, string Name, string Icon, Action Use, Func<bool> On = null);

/// <summary>
/// Favourite powers in a circle. Hold the key, point, let go. A quick tap leaves it open to click instead.
/// </summary>
public class WheelMenu : IClickableMenu
{
    public const int Slots = 8;
    // closer to the middle than this picks nothing
    const int DeadZone = 70;
    const int CardWide = 156, CardTall = 98;

    readonly ModEntry _mod;
    readonly SButton _key;
    readonly List<Shortcut> _all;
    readonly int _opened = Game1.ticks;
    bool _holding = true, _editing;
    readonly List<(Rectangle Box, Action Click)> _buttons = new();

    Theme T => _mod.Theme;

    public WheelMenu(ModEntry mod, SButton key)
    {
        _mod = mod;
        _key = key;
        _all = mod.Shortcuts();
        Game1.playSound("shwip");
    }

    /// <summary>What's on the wheel, in the order it was chosen; the first sits at the top.</summary>
    public List<Shortcut> Chosen()
        => _mod.Config.WheelSlots.Select(id => _all.FirstOrDefault(s => s.Id == id)).Where(s => s != null).Take(Slots).ToList();

    static Point Middle => new(Game1.uiViewport.Width / 2, Game1.uiViewport.Height / 2 - 24);

    static int Radius => Math.Min(250, Game1.uiViewport.Height / 2 - 130);

    public Rectangle CardAt(int index, int count)
    {
        double angle = -Math.PI / 2 + index * Math.PI * 2 / count;
        var middle = Middle;
        return new Rectangle(middle.X + (int)(Math.Cos(angle) * (Radius + 14)) - CardWide / 2, middle.Y + (int)(Math.Sin(angle) * Radius) - CardTall / 2, CardWide, CardTall);
    }

    /// <summary>The slice the mouse is pointing at, or -1 near the middle or far outside.</summary>
    public int Pointed(Point mouse, int count)
    {
        if (count == 0) return -1;
        var gap = new Vector2(mouse.X - Middle.X, mouse.Y - Middle.Y);
        if (gap.Length() < DeadZone || gap.Length() > Radius + 130) return -1;
        double turn = Math.Atan2(gap.Y, gap.X) + Math.PI / 2;
        if (turn < 0) turn += Math.PI * 2;
        return (int)Math.Round(turn / (Math.PI * 2 / count)) % count;
    }

    static Point Mouse => new(Game1.getMouseX(true), Game1.getMouseY(true));

    public void Use(Shortcut shortcut)
    {
        exitThisMenu(false);
        Game1.playSound("smallSelect");
        shortcut.Use();
        _mod.SaveConfig();
    }

    /// <summary>The key was let go: use what's pointed at; a quick tap leaves the wheel open.</summary>
    public void Released(Point mouse)
    {
        _holding = false;
        if (_editing) return;
        var chosen = Chosen();
        int at = Pointed(mouse, chosen.Count);
        if (at >= 0) Use(chosen[at]);
        else if (Game1.ticks - _opened > 18) exitThisMenu();
    }

    public override void update(GameTime time)
    {
        base.update(time);
        // a key the mod has taken from the game reads as blocked rather than down while it's held
        if (_holding && !_mod.Helper.Input.IsDown(_key) && !_mod.Helper.Input.IsSuppressed(_key)) Released(Mouse);
    }

    public override void receiveLeftClick(int x, int y, bool playSound = true)
    {
        foreach (var (box, click) in _buttons.ToList())
            if (box.Contains(x, y)) { click(); return; }
        if (_editing) return;
        var chosen = Chosen();
        int at = Pointed(new Point(x, y), chosen.Count);
        if (at >= 0) Use(chosen[at]);
        else exitThisMenu();
    }

    public override void receiveRightClick(int x, int y, bool playSound = true) => exitThisMenu();

    public override void receiveKeyPress(Keys key)
    {
        if (key == Keys.Escape) exitThisMenu();
        else if (!_holding && _key.TryGetKeyboard(out var mine) && key == mine) exitThisMenu();
    }

    public override void draw(SpriteBatch b)
    {
        _buttons.Clear();
        ValleyFinder.Draw.Rect(b, new Rectangle(0, 0, Game1.uiViewport.Width, Game1.uiViewport.Height), Color.Black * 0.45f);
        if (_editing) DrawEditor(b);
        else DrawWheel(b);
        drawMouse(b);
    }

    void Centred(SpriteBatch b, string text, int x, int y, Color colour, float scale, int widest)
    {
        float full = Game1.smallFont.MeasureString(ValleyFinder.Draw.Clean(text)).X;
        // a long name is made smaller rather than cut short
        if (full * scale > widest) scale = widest / full;
        ValleyFinder.Draw.Line(b, text, new Vector2(x - full * scale / 2f, y), colour, widest + 2, scale);
    }

    void Card(SpriteBatch b, Rectangle box, Shortcut shortcut, bool lit, string under = null)
    {
        ValleyFinder.Draw.Panel(b, box, T);
        if (lit) ValleyFinder.Draw.Rect(b, new Rectangle(box.X + 4, box.Y + 4, box.Width - 8, box.Height - 8), T.Accent * 0.45f);
        _mod.DrawShortcutIcon(b, shortcut, new Rectangle(box.Center.X - 24, box.Y + 10, 48, 48));
        Centred(b, under ?? shortcut.Name, box.Center.X, box.Bottom - 32, T.Text, 0.8f, box.Width - 12);
        // a dot in the corner for switches that are on
        if (shortcut.On?.Invoke() == true) ValleyFinder.Draw.Rect(b, new Rectangle(box.Right - 20, box.Y + 8, 12, 12), Color.LimeGreen);
    }

    void DrawWheel(SpriteBatch b)
    {
        var chosen = Chosen();
        var middle = Middle;
        int at = Pointed(Mouse, chosen.Count);
        for (int i = 0; i < chosen.Count; i++)
        {
            var box = CardAt(i, chosen.Count);
            if (i == at) box.Inflate(8, 6);
            Card(b, box, chosen[i], i == at);
        }

        var centre = new Rectangle(middle.X - 105, middle.Y - 34, 210, 68);
        ValleyFinder.Draw.Panel(b, centre, T);
        var words = chosen.Count == 0 ? "Nothing on it yet"
            : at < 0 ? "Point at one"
            : chosen[at].Name + (chosen[at].On?.Invoke() == true ? " (on)" : "");
        Centred(b, words, middle.X, middle.Y - 12, at < 0 ? T.Faded : T.Accent, 0.85f, 190);

        var edit = new Rectangle(middle.X - 120, Game1.uiViewport.Height - 74, 240, 46);
        ValleyFinder.Draw.Button(b, edit, "Change my wheel", T, false, true);
        _buttons.Add((edit, () => { _editing = true; _holding = false; Game1.playSound("bigSelect"); }));
        Centred(b, _holding ? $"Let go of {_key} to use it" : "Click one to use it. Right click closes.", middle.X, edit.Y - 30, T.Text, 0.8f, 600);
    }

    void DrawEditor(SpriteBatch b)
    {
        const int columns = 6, wide = 156, tall = 98, gap = 8;
        int rows = (_all.Count + columns - 1) / columns;
        var box = new Rectangle(0, 0, columns * (wide + gap) + 24, rows * (tall + gap) + 130);
        box.X = (Game1.uiViewport.Width - box.Width) / 2;
        box.Y = Math.Max(8, (Game1.uiViewport.Height - box.Height) / 2);
        ValleyFinder.Draw.Panel(b, box, T);
        var picked = _mod.Config.WheelSlots;
        int count = Chosen().Count;
        ValleyFinder.Draw.Line(b, $"Pick up to {Slots} for your wheel ({count} chosen). The first sits at the top.", new Vector2(box.X + 18, box.Y + 18), T.Accent, box.Width - 36, 1f);
        for (int i = 0; i < _all.Count; i++)
        {
            var shortcut = _all[i];
            var card = new Rectangle(box.X + 16 + i % columns * (wide + gap), box.Y + 56 + i / columns * (tall + gap), wide, tall);
            int place = picked.IndexOf(shortcut.Id);
            Card(b, card, shortcut, place >= 0, place >= 0 ? $"{place + 1}. {shortcut.Name}" : shortcut.Name);
            _buttons.Add((card, () => Flip(shortcut.Id)));
        }
        var done = new Rectangle(box.Center.X - 100, box.Bottom - 60, 200, 46);
        ValleyFinder.Draw.Button(b, done, "Done", T, true, true);
        _buttons.Add((done, () => { _editing = false; Game1.playSound("bigDeSelect"); }));
    }

    /// <summary>Put something on the wheel or take it off.</summary>
    public void Flip(string id)
    {
        var slots = _mod.Config.WheelSlots;
        // drop names that no longer exist, so they don't use up places
        slots.RemoveAll(s => _all.All(a => a.Id != s));
        if (!slots.Remove(id))
        {
            if (slots.Count >= Slots)
            {
                Game1.playSound("cancel");
                return;
            }
            slots.Add(id);
        }
        Game1.playSound("smallSelect");
        _mod.SaveConfig();
    }
}
