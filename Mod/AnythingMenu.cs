using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using StardewValley;

namespace ValleyFinder;

/// <summary>The "anything" pages of the Magic tab: be and wear, resize, people, play, build and cook.</summary>
public partial class FinderMenu
{
    static string _person = "";
    static bool _cookInvent, _useIngredients;
    static string _dishName = "";
    static int _dishLook;
    static readonly HashSet<string> _dishPowers = new();
    List<NPC> _people;
    List<(string Id, string Name)> _buildings, _recipes;

    bool NamingDish => _tab == Tab.Magic && _magicPage == MagicPage.Cook && _cookInvent;

    void Tell(string problem, string good)
    {
        _magicNote = problem ?? good;
        Game1.playSound(problem == null ? "smallSelect" : "cancel");
    }

    /// <summary>A scrolling grid of things to pick from.</summary>
    void Grid(SpriteBatch b, Rectangle body, int y, int bottom, IReadOnlyList<(string Id, string Name)> items, string chosen,
        Action<string, Rectangle> icon, Action<string> choose, int columns = 4)
    {
        const int row = 44;
        int visible = Math.Max(1, (bottom - y) / row);
        int rows = (items.Count + columns - 1) / columns;
        _scroll = Math.Clamp(_scroll, 0, Math.Max(0, rows - visible));
        int wide = (body.Width - 8 - (columns - 1) * 6) / columns;
        for (int i = _scroll * columns; i < items.Count && i < (_scroll + visible) * columns; i++)
        {
            var (id, name) = items[i];
            var box = new Rectangle(body.X + 4 + i % columns * (wide + 6), y + (i / columns - _scroll) * row, wide, row - 4);
            ValleyFinder.Draw.Rect(b, box, id == chosen ? Color.Lerp(T.Soft, T.Accent, 0.55f) : T.Soft);
            icon?.Invoke(id, new Rectangle(box.X + 4, box.Y + 2, 36, 36));
            Text(b, name, box.X + (icon == null ? 12 : 46), box.Y + 8, null, box.Width - (icon == null ? 18 : 52), 0.8f);
            _buttons.Add((box, () => choose(id)));
        }
        if (rows > visible) Text(b, "Scroll for more", body.Right - 150, bottom + 2, T.Faded, 150, 0.7f);
    }

    void DrawBe(SpriteBatch b, Rectangle body, int y)
    {
        Text(b, "Be anything", body.X + 4, y, T.Accent, body.Width, 0.85f);
        y += 26;
        y += DrawAnimals(b, body, y, "Be yourself", Looks.Form, id => Looks.Form = id) + 6;
        int x = body.X + 4, half = (body.Width - 14) / 2;
        var held = Game1.player.CurrentItem;
        Add(b, new Rectangle(x, y, half, 46), held == null ? "Wear anything: hold something first" : "Wear my " + held.DisplayName, () =>
        {
            Looks.Worn = held.QualifiedItemId;
            Tell(null, $"You're wearing the {held.DisplayName}. You still have it.");
        }, held != null, held != null);
        Add(b, new Rectangle(x + half + 6, y, half, 46), "Take it off", () => Looks.Worn = "", false, Looks.Worn != "");
    }

    void DrawSize(SpriteBatch b, Rectangle body, int y)
    {
        var names = Looks.Sizes.Select(s => s.Name).ToList();
        foreach (var (id, label) in Looks.SizeOf)
            y += Choices(b, body, y, label, names, Looks.SizeChoice(id), i => Looks.SetSize(id, i), 5) + 8;
        Text(b, "Mount size changes the animals you ride, not the normal horse.", body.X + 4, y, T.Faded, body.Width, 0.75f);
    }

    void DrawPeople(SpriteBatch b, Rectangle body, int y)
    {
        _people ??= Villagers.All();
        var items = _people.Select(n => (n.Name, n.displayName)).ToList();
        Grid(b, body, y, body.Bottom - 118, items, _person, (id, box) =>
        {
            var npc = _people.First(n => n.Name == id);
            b.Draw(npc.Sprite.Texture, new Rectangle(box.X + 8, box.Y + 2, 20, 32), new Rectangle(0, 0, 16, 24), Color.White);
        }, id => _person = id, 5);

        var chosen = _people.FirstOrDefault(n => n.Name == _person);
        var friends = _mod.Villagers;
        int x = body.X + 4, third = (body.Width - 20) / 3;
        y = body.Bottom - 96;
        Add(b, new Rectangle(x, y, third, 48), chosen == null ? "Summon: pick someone" : "Summon " + chosen.displayName, () =>
        {
            var problem = friends.Summon(chosen);
            if (problem == null) exitThisMenu(false);
            else Tell(problem, "");
        }, chosen != null, chosen != null);
        Add(b, new Rectangle(x + third + 6, y, third, 48), chosen == null ? "Hire: pick someone" : "Hire " + chosen.displayName, () =>
        {
            var problem = friends.Hire(chosen);
            if (problem == null) exitThisMenu(false);
            else Tell(problem, "");
        }, chosen != null, chosen != null);
        Add(b, new Rectangle(x + (third + 6) * 2, y, third, 48),
            friends.Hired == null ? "No sidekick" : $"Send {friends.Hired.displayName} home", () => friends.Dismiss(), false, friends.Hired != null);
    }

    void DrawPlay(SpriteBatch b, Rectangle body, int y)
    {
        int x = body.X + 4, half = (body.Width - 14) / 2;
        void Row(string button, Action click, string explain, bool lit = false)
        {
            Add(b, new Rectangle(x, y, half, 50), button, click, lit);
            Text(b, explain, x + half + 14, y + 14, T.Faded, half - 14, 0.8f);
            y += 62;
        }
        var me = Game1.player;
        Row("Plant what I'm holding", () =>
        {
            var problem = _mod.Plants.Sow(me.GetGrabTile());
            if (problem == null) exitThisMenu(false);
            else Tell(problem, "");
        }, $"Right click it after {Plants.Days} days to pick. Delete digs it up.", true);
        Row($"Throw what I'm holding ({Config.ThrowKey})", () =>
        {
            var facing = me.FacingDirection;
            var aim = new Vector2(facing == 1 ? 1 : facing == 3 ? -1 : 0, facing == 2 ? 1 : facing == 0 ? -1 : 0);
            exitThisMenu(false);
            if (_mod.Antics.Throw(me.getStandingPosition() + aim * 4 * 64f) is { } problem) Game1.showRedMessage(problem);
        }, $"In game, {Config.ThrowKey} throws towards the mouse.");
        Row($"Sit down ({Config.SitKey})", () =>
        {
            exitThisMenu(false);
            if (_mod.Antics.SitToggle() is { } problem) Game1.showRedMessage(problem);
        }, "Anywhere. Move to get up. Slowly gives energy back.");
        Row("Fish anywhere: " + OnOff(_mod.Antics.FishAnywhere), () => _mod.Antics.FishAnywhere = !_mod.Antics.FishAnywhere,
            "With a rod: click dry land, wait for the !, click again.", _mod.Antics.FishAnywhere);
    }

    void DrawBuild(SpriteBatch b, Rectangle body, int y)
    {
        Text(b, "Pick a building, then click where it goes. It's free and instant.", body.X + 4, y, T.Accent, body.Width, 0.85f);
        y += 28;
        _buildings ??= Builder.Kinds();
        Grid(b, body, y, body.Bottom - 108, _buildings, "", null, id =>
        {
            exitThisMenu(false);
            _mod.Placing.Off();
            _mod.Painter.Off();
            _mod.Builder.Start(id);
        }, 3);
        y = body.Bottom - 86;
        Add(b, new Rectangle(body.X + 4, y, body.Width - 8, 42), "Take down a building I made this way", () =>
        {
            exitThisMenu(false);
            _mod.Placing.Off();
            _mod.Painter.Off();
            _mod.Builder.StartRemoving();
        });
    }

    void DrawCook(SpriteBatch b, Rectangle body, int y)
    {
        int x = body.X + 4, half = (body.Width - 14) / 2;
        Add(b, new Rectangle(x, y, half, 40), "Cook anything", () => { _cookInvent = false; _scroll = 0; }, !_cookInvent);
        Add(b, new Rectangle(x + half + 6, y, half, 40), "Invent my own dish", () => { _cookInvent = true; _scroll = 0; }, _cookInvent);
        y += 50;
        if (_cookInvent) DrawInvent(b, body, y);
        else DrawRecipes(b, body, y);
    }

    void DrawRecipes(SpriteBatch b, Rectangle body, int y)
    {
        int x = body.X + 4, half = (body.Width - 14) / 2;
        Add(b, new Rectangle(x, y, half, 40), _useIngredients ? "Using my ingredients" : "Free (no ingredients)", () => _useIngredients = !_useIngredients);
        Add(b, new Rectangle(x + half + 6, y, half, 40), "Learn every recipe", () => Tell(null, $"Learned {_mod.Kitchen.LearnAll()} new recipes."));
        y += 48;
        _recipes ??= Kitchen.Recipes().Select(k => (k, new CraftingRecipe(k, true).DisplayName)).ToList();
        Grid(b, body, y, body.Bottom - 40, _recipes, "", (id, box) =>
        {
            var data = new CraftingRecipe(id, true).GetItemData();
            ValleyFinder.Draw.Item(b, data.QualifiedItemId, box);
        }, id =>
        {
            var message = _mod.Kitchen.Cook(id, _useIngredients, out bool worked);
            _magicNote = message;
            Game1.playSound(worked ? "coin" : "cancel");
        });
    }

    void CookDish()
    {
        if (_dishPowers.Count == 0) { Tell("Pick at least one power first.", ""); return; }
        var dish = Kitchen.Invent(_dishName, Kitchen.Looks[_dishLook], _dishPowers);
        Relics.Give(dish);
        _magicNote = $"Cooked {dish.DisplayName}. Eat it for its powers until you sleep.";
        Game1.playSound("reward");
    }

    void DrawInvent(SpriteBatch b, Rectangle body, int y)
    {
        int x = body.X + 4, half = (body.Width - 14) / 2;
        var box = new Rectangle(x, y, half, 44);
        ValleyFinder.Draw.Rect(b, box, T.Soft);
        ValleyFinder.Draw.Border(b, box, T.Accent, 2);
        bool caret = Game1.currentGameTime.TotalGameTime.Milliseconds < 500;
        if (_dishName.Length == 0) Text(b, "Type a name for your dish..." + (caret ? " |" : ""), box.X + 12, box.Y + 9, T.Faded, box.Width - 20);
        else Text(b, _dishName + (caret ? "|" : ""), box.X + 12, box.Y + 9, null, box.Width - 20);
        int right = x + half + 6;
        Add(b, new Rectangle(right, y, 90, 44), "Back", () => _dishLook = (_dishLook + Kitchen.Looks.Length - 1) % Kitchen.Looks.Length);
        ValleyFinder.Draw.Item(b, Kitchen.Looks[_dishLook], new Rectangle(right + 104, y + 2, 40, 40));
        Add(b, new Rectangle(right + 158, y, 90, 44), "Next", () => _dishLook = (_dishLook + 1) % Kitchen.Looks.Length);
        Text(b, ItemRegistry.GetDataOrErrorItem(Kitchen.Looks[_dishLook]).DisplayName, right + 258, y + 10, T.Faded, half - 258, 0.85f);
        y += 52;
        for (int i = 0; i < Relics.Passive.Length; i++)
        {
            var (id, name) = Relics.Passive[i];
            bool on = _dishPowers.Contains(id);
            Add(b, new Rectangle(x + i % 2 * (half + 6), y + i / 2 * 40, half, 36), name + (on ? ": ON" : ""), () =>
            {
                if (!_dishPowers.Remove(id)) _dishPowers.Add(id);
            }, on);
        }
        y += (Relics.Passive.Length + 1) / 2 * 40 + 6;
        Add(b, new Rectangle(x, y, body.Width - 8, 46), "COOK MY DISH", CookDish, true);
    }
}
