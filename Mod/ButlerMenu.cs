using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using StardewValley;

namespace ValleyFinder;

/// <summary>The Butlers page: how many there are, and what each one is told to do.</summary>
public partial class FinderMenu
{
    static int _butler;

    void DrawButlers(SpriteBatch b, Rectangle body, int y)
    {
        var butlers = _mod.Butlers;
        var all = butlers.All;
        int x = body.X + 4, half = (body.Width - 14) / 2;
        _butler = Math.Clamp(_butler, 0, Math.Max(0, all.Count - 1));

        // one button for each, and one to add another
        int wide = (body.Width - 8 - (Butlers.Limit * 6)) / (Butlers.Limit + 1);
        for (int i = 0; i < all.Count; i++)
        {
            int which = i;
            var box = new Rectangle(x + i * (wide + 6), y, wide, 44);
            Add(b, box, "      " + Butlers.Colours[all[i].Colour % Butlers.Colours.Length].Name, () => { _butler = which; _magicNote = ""; }, _butler == i);
            if (Critters.Find("Junimo") is { } junimo)
                Critters.DrawIcon(b, junimo with { Tint = Butlers.Colours[all[i].Colour % Butlers.Colours.Length].Tint }, new Rectangle(box.X + 6, box.Y + 6, 32, 32));
        }
        Add(b, new Rectangle(x + all.Count * (wide + 6), y, wide, 44), "+ Add", () =>
        {
            if (butlers.Add() != null) _butler = butlers.All.Count - 1;
        }, false, all.Count < Butlers.Limit);
        y += 54;

        if (all.Count == 0)
        {
            Text(b, "No butlers yet. Press + Add for a Junimo that does jobs for you. You can have six.", x, y, null, body.Width);
            return;
        }
        var chosen = all[_butler];

        var post = chosen.Stays ? Game1.getLocationFromName(chosen.Where) : null;
        int three = (body.Width - 20) / 3;
        // closing the menu so the map can be clicked
        void Point(Butlers.Pointing what)
        {
            exitThisMenu(false);
            _mod.Placing.Off();
            _mod.Painter.Off();
            _mod.Builder.Off();
            butlers.Choose(chosen, what);
        }
        Add(b, new Rectangle(x, y, three, 40), "Follow me", () => butlers.Follow(chosen), !chosen.Stays);
        Add(b, new Rectangle(x + three + 6, y, three, 40), "Stay where I'm standing", () =>
            Tell(butlers.StayHere(chosen), "It'll stay here and work, even while you're elsewhere."), chosen.Stays);
        Add(b, new Rectangle(x + 2 * (three + 6), y, three, 40), "Click where to work", () => Point(Butlers.Pointing.Post));
        y += 46;

        Add(b, new Rectangle(x, y, three, 40), chosen.ToBackpack ? "Loot: my backpack" : "Loot: into chests",
            () => { chosen.ToBackpack = !chosen.ToBackpack; butlers.Save(); }, !chosen.ToBackpack);
        Add(b, new Rectangle(x + three + 6, y, three, 40), "Click its chest", () => Point(Butlers.Pointing.Chest), chosen.ChestWhere != null);
        Add(b, new Rectangle(x + 2 * (three + 6), y, three, 40), "Use the nearest chest", () => butlers.NearestChest(chosen), false, chosen.ChestWhere != null);
        y += 46;

        var where = chosen.Stays ? $"Works at {post?.DisplayName ?? chosen.Where} ({chosen.X}, {chosen.Y})." : "Walks with you and works around you.";
        var chest = chosen.ToBackpack ? "" : chosen.ChestWhere == null ? "  Loot goes to the nearest chest."
            : $"  Loot goes to the chest at {Game1.getLocationFromName(chosen.ChestWhere)?.DisplayName ?? chosen.ChestWhere} ({chosen.ChestX}, {chosen.ChestY}).";
        Text(b, where + chest, x, y, T.Faded, body.Width, 0.75f);
        y += 24;

        for (int i = 0; i < Butlers.Reaches.Length; i++)
        {
            int reach = i;
            Add(b, new Rectangle(x + i * (three + 6), y, three, 40), "Reach: " + Butlers.Reaches[i].Name,
                () => { chosen.Reach = reach; butlers.Save(); }, chosen.Reach == i);
        }
        y += 48;

        Text(b, "Jobs (pick as many as you like)", x, y, T.Accent, body.Width, 0.85f);
        y += 26;
        for (int i = 0; i < Butlers.Jobs.Length; i++)
        {
            var (id, name) = Butlers.Jobs[i];
            bool on = chosen.Jobs.Contains(id);
            int done = chosen.Count(id);
            Add(b, new Rectangle(x + i % 2 * (half + 6), y + i / 2 * 42, half, 38), name + (on ? ": ON" : "") + (done > 0 ? $"  ({done})" : ""),
                () => butlers.Toggle(chosen, id), on);
        }
        y += (Butlers.Jobs.Length + 1) / 2 * 42 + 6;

        Add(b, new Rectangle(x, y, body.Width - 8, 40), "Send this butler away", () => butlers.Remove(chosen));
        y += 48;
        Text(b, "Planting uses seeds from its chest or your backpack. With no room for loot, it leaves things where they are.", x, y, T.Faded, body.Width, 0.75f);
    }
}
