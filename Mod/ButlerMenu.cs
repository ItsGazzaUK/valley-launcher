using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using StardewValley;

namespace ValleyFinder;

/// <summary>The Butlers page: how many there are, and what each one is told to do.</summary>
public partial class FinderMenu
{
    static int _butler;

    void RemoveButler(Butlers.Butler gone)
    {
        var butlers = _mod.Butlers;
        var name = Butlers.NameOf(gone);
        // keep the same one selected where possible
        int at = butlers.All.IndexOf(gone);
        butlers.Remove(gone);
        if (at < _butler) _butler--;
        _magicNote = $"{name} has been removed.";
    }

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
            var box = new Rectangle(x + i * (wide + 6), y, wide - 32, 44);
            var name = Butlers.Coloured(all[i].Look) ? Butlers.Colours[all[i].Colour % Butlers.Colours.Length].Name : Butlers.NameOf(all[i]);
            Add(b, box, "      " + name, () => { _butler = which; _magicNote = ""; }, _butler == i);
            if (Butlers.KindOf(all[i].Look, all[i].Colour) is { } kind)
                Critters.DrawIcon(b, kind, new Rectangle(box.X + 6, box.Y + 6, 32, 32));
            Add(b, new Rectangle(box.Right + 2, y, 30, 44), "X", () => RemoveButler(all[which]));
        }
        Add(b, new Rectangle(x + all.Count * (wide + 6), y, wide, 44), "+ Add", () => OpenPicker(-1), false, all.Count < Butlers.Limit);
        y += 54;

        if (all.Count == 0)
        {
            Text(b, "No butlers yet. Press + Add and pick who you want to do your jobs. You can have six.", x, y, null, body.Width);
            return;
        }
        var chosen = all[_butler];

        int row = (body.Width - 20) / 3;
        Add(b, new Rectangle(x, y, row, 40), "Change who it is", () => OpenPicker(_butler), true);
        Add(b, new Rectangle(x + row + 6, y, row, 40), "Remove this butler", () => RemoveButler(chosen));
        Add(b, new Rectangle(x + 2 * (row + 6), y, row, 40), "Remove all butlers", () =>
        {
            foreach (var each in all.ToList()) butlers.Remove(each);
            _magicNote = "All your butlers have gone.";
        });
        y += 46;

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
        int four = (body.Width - 26) / 4;
        Add(b, new Rectangle(x, y, four, 40), "Follow me", () => butlers.Follow(chosen), !chosen.Stays);
        Add(b, new Rectangle(x + four + 6, y, four, 40), "Stay here", () =>
            Tell(butlers.StayHere(chosen), "It'll stay here and work, even while you're elsewhere."), chosen.Stays && post is not null && !post.isStructure.Value);
        Add(b, new Rectangle(x + 2 * (four + 6), y, four, 40), "Click where to work", () => Point(Butlers.Pointing.Post));
        Add(b, new Rectangle(x + 3 * (four + 6), y, four, 40), "Go in a barn...", () => OpenPicker(_butler, building: true), post is not null && post.isStructure.Value);
        y += 46;

        Add(b, new Rectangle(x, y, three, 40), chosen.ToBackpack ? "Loot: my backpack" : "Loot: into chests",
            () => { chosen.ToBackpack = !chosen.ToBackpack; butlers.Save(); }, !chosen.ToBackpack);
        Add(b, new Rectangle(x + three + 6, y, three, 40), "Click its chest", () => Point(Butlers.Pointing.Chest), chosen.ChestWhere != null);
        Add(b, new Rectangle(x + 2 * (three + 6), y, three, 40), "Use the nearest chest", () => butlers.NearestChest(chosen), false, chosen.ChestWhere != null);
        y += 46;

        var where = !chosen.Stays ? "Walks with you and works around you."
            : post == null ? "The building it worked in has gone."
            : post.isStructure.Value ? $"Works inside the {post.ParentBuilding?.buildingType.Value ?? "building"}."
            : $"Works at {post.DisplayName} ({chosen.X}, {chosen.Y}).";
        var chest = chosen.ToBackpack ? "" : chosen.ChestWhere == null ? "  Loot goes to the nearest chest."
            : $"  Loot goes to the chest at {Game1.getLocationFromName(chosen.ChestWhere)?.DisplayName ?? chosen.ChestWhere} ({chosen.ChestX}, {chosen.ChestY}).";
        var now = chosen.Break == Butlers.Pastime.None ? "" : chosen.Break == Butlers.Pastime.Nap ? "  Having a nap." : "  On a break.";
        Text(b, where + chest + now, x, y, T.Faded, body.Width, 0.75f);
        y += 24;

        for (int i = 0; i < Butlers.Reaches.Length; i++)
        {
            int reach = i;
            Add(b, new Rectangle(x + i * (four + 6), y, four, 40), "Reach: " + Butlers.Reaches[i].Name,
                () => { chosen.Reach = reach; butlers.Save(); }, chosen.Reach == i);
        }
        Add(b, new Rectangle(x + 3 * (four + 6), y, four, 40), chosen.NoBreaks ? "No breaks" : "Takes breaks",
            () => { chosen.NoBreaks = !chosen.NoBreaks; butlers.Save(); }, !chosen.NoBreaks);
        y += 48;

        Text(b, "Jobs (pick as many as you like)", x, y, T.Accent, body.Width, 0.85f);
        y += 26;
        for (int i = 0; i < Butlers.Jobs.Length; i++)
        {
            var (id, name) = Butlers.Jobs[i];
            bool on = chosen.Jobs.Contains(id);
            int done = chosen.Count(id);
            Add(b, new Rectangle(x + i % 2 * (half + 6), y + i / 2 * 36, half, 33), name + (on ? ": ON" : "") + (done > 0 ? $"  ({done})" : ""),
                () => butlers.Toggle(chosen, id), on);
        }
        y += (Butlers.Jobs.Length + 1) / 2 * 36 + 4;

        Text(b, "Planting uses seeds from its chest or your backpack. With no room for loot, it leaves things where they are.", x, y, T.Faded, body.Width, 0.75f);
    }
}
