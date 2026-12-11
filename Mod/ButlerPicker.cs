using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using StardewValley;

namespace ValleyFinder;

/// <summary>The pop-up for choosing who a butler is.</summary>
public partial class FinderMenu
{
    static readonly string[] PickerGroups = { "Junimos & slimes", "Farm animals", "Pets", "Villagers" };
    static int _pickerGroup;

    bool _picking, _pickingBuilding;
    /// <summary>Which butler is being changed; -1 while adding a new one.</summary>
    int _pickFor;
    Rectangle _pickerBox;
    List<(CritterKind Kind, string Look, int? Colour, string Name)> _choices;

    bool Picking => _picking && _tab == Tab.Magic && _magicPage == MagicPage.Butlers;

    void OpenPicker(int butler, bool building = false)
    {
        _picking = true;
        _pickingBuilding = building;
        _pickFor = butler;
        _choices = null;
        _scroll = 0;
        Game1.playSound("bigSelect");
    }

    void ClosePicker()
    {
        _picking = false;
        _scroll = 0;
        Game1.playSound("bigDeSelect");
    }

    List<(CritterKind, string, int?, string)> Choosable(int group)
    {
        if (group == 0)
            return new[] { "Junimo", "Slime" }
                .SelectMany(look => Enumerable.Range(0, Butlers.Colours.Length)
                    .Select(c => (Butlers.KindOf(look, c), look, (int?)c, $"{Butlers.Colours[c].Name} {look.ToLowerInvariant()}")))
                .ToList();
        if (group == 3)
            return Villagers.All().Where(n => n.Sprite?.textureName.Value != null)
                .Select(n => (Butlers.VillagerKind(n), "Villager:" + n.Name, (int?)null, n.displayName)).ToList();
        return Critters.All.Where(k => group == 1 ? k.Id.StartsWith("Farm:") : k.Id is "Cat" or "Dog")
            .Select(k => (k, k.Id, (int?)null, k.Name)).ToList();
    }

    void Pick(string look, int? colour)
    {
        var butlers = _mod.Butlers;
        if (_pickFor >= 0 && _pickFor < butlers.All.Count) butlers.Become(butlers.All[_pickFor], look, colour);
        else if (butlers.Add(look, colour) != null) _butler = butlers.All.Count - 1;
        _picking = false;
        _scroll = 0;
        Game1.playSound("achievement");
    }

    /// <summary>Which barn, coop or shed to go into.</summary>
    void DrawWorkplaces(SpriteBatch b, Rectangle box, int x, int y, int inner)
    {
        Text(b, "Which building should this butler work in?", x, y + 4, T.Accent, inner - 70);
        Add(b, new Rectangle(box.Right - 60, y, 44, 36), "X", ClosePicker);
        y += 50;
        var places = Butlers.Workplaces();
        if (places.Count == 0)
        {
            Text(b, "There's no barn, coop or shed on your farm yet. You can put one up on the Build page.", x, y, null, inner);
            return;
        }
        const int columns = 4, tall = 138;
        int visible = Math.Max(1, (box.Bottom - 30 - y) / tall);
        int rows = (places.Count + columns - 1) / columns;
        _scroll = Math.Clamp(_scroll, 0, Math.Max(0, rows - visible));
        int wide = (inner - (columns - 1) * 8) / columns;
        for (int i = _scroll * columns; i < places.Count && i < (_scroll + visible) * columns; i++)
        {
            var building = places[i];
            var card = new Rectangle(x + i % columns * (wide + 8), y + (i / columns - _scroll) * tall, wide, tall - 8);
            bool hover = card.Contains(Game1.getMouseX(), Game1.getMouseY());
            ValleyFinder.Draw.Rect(b, card, hover ? Color.Lerp(T.Soft, T.Accent, 0.4f) : T.Soft);
            var source = building.getSourceRect();
            float scale = Math.Min((card.Width - 16f) / source.Width, 90f / source.Height);
            b.Draw(building.texture.Value, new Vector2(card.Center.X - source.Width * scale / 2f, card.Y + 6), source, Color.White, 0f, Vector2.Zero, scale, SpriteEffects.None, 1f);
            var inside = building.GetIndoors();
            var label = building.buildingType.Value + (inside is AnimalHouse house ? $"  ({house.animalsThatLiveHere.Count} animal{(house.animalsThatLiveHere.Count == 1 ? "" : "s")})" : "");
            Text(b, label, card.X + 8, card.Bottom - 28, null, card.Width - 12, 0.75f);
            _buttons.Add((card, () =>
            {
                var butlers = _mod.Butlers;
                if (_pickFor >= 0 && _pickFor < butlers.All.Count)
                    Tell(butlers.SendInto(butlers.All[_pickFor], building), $"Off it goes to the {building.buildingType.Value}.");
                _picking = false;
            }));
        }
    }

    void DrawPicker(SpriteBatch b, Rectangle window)
    {
        // everything behind is dimmed and can't be clicked
        _buttons.Clear();
        _sliders.Clear();
        ValleyFinder.Draw.Rect(b, window, Color.Black * 0.6f);
        var box = _pickerBox = new Rectangle(window.X + 40, window.Y + 50, window.Width - 80, window.Height - 80);
        ValleyFinder.Draw.Panel(b, box, T);
        int x = box.X + 16, y = box.Y + 12, inner = box.Width - 32;
        if (_pickingBuilding)
        {
            DrawWorkplaces(b, box, x, y, inner);
            return;
        }
        Text(b, _pickFor >= 0 ? "Who should this butler be?" : "Pick your new butler", x, y + 4, T.Accent, inner - 70);
        Add(b, new Rectangle(box.Right - 60, y, 44, 36), "X", ClosePicker);
        y += 46;

        int each = (inner - 18) / PickerGroups.Length;
        for (int i = 0; i < PickerGroups.Length; i++)
        {
            int group = i;
            Add(b, new Rectangle(x + i * (each + 6), y, each, 40), PickerGroups[i], () => { _pickerGroup = group; _choices = null; _scroll = 0; }, _pickerGroup == i);
        }
        y += 50;

        _choices ??= Choosable(_pickerGroup);
        const int columns = 6, tall = 108;
        int visible = Math.Max(1, (box.Bottom - 30 - y) / tall);
        int rows = (_choices.Count + columns - 1) / columns;
        _scroll = Math.Clamp(_scroll, 0, Math.Max(0, rows - visible));
        int wide = (inner - (columns - 1) * 8) / columns;
        for (int i = _scroll * columns; i < _choices.Count && i < (_scroll + visible) * columns; i++)
        {
            var (kind, look, colour, name) = _choices[i];
            var card = new Rectangle(x + i % columns * (wide + 8), y + (i / columns - _scroll) * tall, wide, tall - 8);
            bool hover = card.Contains(Game1.getMouseX(), Game1.getMouseY());
            ValleyFinder.Draw.Rect(b, card, hover ? Color.Lerp(T.Soft, T.Accent, 0.4f) : T.Soft);
            if (kind != null) Critters.DrawIcon(b, kind, new Rectangle(card.X + 8, card.Y + 6, card.Width - 16, 64));
            var size = Game1.smallFont.MeasureString(ValleyFinder.Draw.Clean(name)) * 0.75f;
            Text(b, name, card.X + Math.Max(4, (card.Width - (int)size.X) / 2), card.Bottom - 26, null, card.Width - 8, 0.75f);
            _buttons.Add((card, () => Pick(look, colour)));
        }
        if (rows > visible) Text(b, "Mouse wheel for more", x, box.Bottom - 24, T.Faded, inner, 0.7f);
    }
}
