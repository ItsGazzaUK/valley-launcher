using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using StardewValley;

namespace ValleyFinder;

/// <summary>Leads the player to a target: an arrow on screen, a box on the tile, and the right door to use.</summary>
public class Tracker
{
    record Way(Point Tile, string Target);

    Hit _target;
    Point? _pointAt;
    string _label = "";
    Dictionary<string, List<Way>> _graph;
    // door and ladder tiles per map; reading every tile is slow, and a map object only changes if it's reloaded
    readonly System.Runtime.CompilerServices.ConditionalWeakTable<xTile.Map, List<(int X, int Y, string Action)>> _tileActions = new();

    public bool Active => _target != null;
    public string Label => _label;
    public Point? PointAt => _pointAt;

    public void Track(Hit hit)
    {
        _target = hit;
        _graph = null;
        Update();
    }

    public void Stop()
    {
        _target = null;
        _pointAt = null;
        _label = "";
    }

    /// <summary>Doors and buildings can change overnight.</summary>
    public void NewDay() => _graph = null;

    /// <summary>Read the maps ahead of time, so pointing at something is instant.</summary>
    public void Warm()
    {
        foreach (var location in Finder.Locations())
            if (location.map != null) TileActions(location);
    }

    List<(int X, int Y, string Action)> TileActions(GameLocation loc)
    {
        if (_tileActions.TryGetValue(loc.map, out var found)) return found;
        found = new List<(int, int, string)>();
        foreach (var (layerName, property) in new[] { ("Buildings", "Action"), ("Back", "TouchAction") })
        {
            var layer = loc.map.GetLayer(layerName);
            if (layer == null) continue;
            for (int x = 0; x < layer.LayerWidth; x++)
                for (int y = 0; y < layer.LayerHeight; y++)
                {
                    if (layer.Tiles[x, y] == null) continue;
                    var action = loc.doesTileHaveProperty(x, y, property, layerName);
                    if (action != null && (action.Contains("Warp") || action is "EnterSewer" or "WizardHatch" or "SkullDoor" or "BusTicket" or "BoatTicket"
                                           || action.StartsWith("SkullDoor") || action.StartsWith("WizardHatch")))
                        found.Add((x, y, action));
                }
        }
        _tileActions.AddOrUpdate(loc.map, found);
        return found;
    }

    public void Update()
    {
        if (_target == null) return;
        var here = Game1.player.currentLocation;
        var goal = _target.Location;
        Point? tile = _target.Tile;
        if (_target.Npc != null)
        {
            goal = _target.Npc.currentLocation;
            tile = goal == null ? null : _target.Npc.TilePoint;
        }
        string title = _target.Title;
        _pointAt = null;
        if (here == null) return;
        if (goal == null)
        {
            _label = title + ": not around right now";
            return;
        }

        if (goal.NameOrUniqueName == here.NameOrUniqueName)
        {
            if (tile == null) { Arrive(); return; }
            var me = Game1.player.TilePoint;
            if (Math.Abs(me.X - tile.Value.X) <= 2 && Math.Abs(me.Y - tile.Value.Y) <= 2) { Arrive(); return; }
            _pointAt = tile;
            _label = $"{title} - {Math.Abs(me.X - tile.Value.X) + Math.Abs(me.Y - tile.Value.Y)} steps";
            return;
        }

        var door = NextDoor(here.NameOrUniqueName, goal.NameOrUniqueName, out string via);
        _pointAt = door;
        _label = door == null
            ? $"{title} - in {Finder.PlaceName(goal)} (no walking route found)"
            : $"{title} - in {Finder.PlaceName(goal)}, go through to {via}";
    }

    void Arrive()
    {
        Game1.playSound("reward");
        Game1.addHUDMessage(new HUDMessage("Found: " + _target.Title, HUDMessage.newQuest_type));
        Stop();
    }

    // ---------------------------------------------------------------- route finding

    Dictionary<string, List<Way>> Graph()
    {
        if (_graph != null) return _graph;
        var graph = new Dictionary<string, List<Way>>();
        var locations = Finder.Locations().ToList();
        var names = new HashSet<string>(locations.Select(l => l.NameOrUniqueName));

        foreach (var loc in locations)
        {
            var ways = new List<Way>();
            void Add(int x, int y, string target)
            {
                if (!string.IsNullOrEmpty(target) && names.Contains(target)) ways.Add(new Way(new Point(x, y), target));
            }

            foreach (var warp in loc.warps) Add(warp.X, warp.Y, warp.TargetName);
            foreach (var door in loc.doors.Pairs) Add(door.Key.X, door.Key.Y, door.Value);
            foreach (var building in loc.buildings)
                if (building.HasIndoors())
                {
                    var p = building.getPointForHumanDoor();
                    Add(p.X, p.Y, building.GetIndoorsName());
                }

            // doors and ladders that are tile actions rather than warps
            if (loc.map != null)
                foreach (var (x, y, action) in TileActions(loc)) Add(x, y, ActionTarget(action, names));
            graph[loc.NameOrUniqueName] = ways;
        }
        return _graph = graph;
    }

    static string ActionTarget(string action, HashSet<string> names)
    {
        var parts = action.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0) return null;
        switch (parts[0])
        {
            case "EnterSewer": return "Sewer";
            case "WizardHatch": return "WizardHouseBasement";
            case "SkullDoor": return "SkullCave";
            case "WarpCommunityCenter": return "CommunityCenter";
            case "WarpGreenhouse": return "Greenhouse";
            case "BusTicket": return "Desert";
            case "BoatTicket": return "IslandSouth";
        }
        return parts[0].Contains("Warp") ? parts.Skip(1).FirstOrDefault(names.Contains) : null;
    }

    /// <summary>The tile in the current location to head for, using the fewest doors.</summary>
    Point? NextDoor(string from, string to, out string via)
    {
        via = null;
        var graph = Graph();
        if (!graph.ContainsKey(from)) return null;

        var cameFrom = new Dictionary<string, string> { [from] = null };
        var queue = new Queue<string>();
        queue.Enqueue(from);
        while (queue.Count > 0 && !cameFrom.ContainsKey(to))
        {
            var current = queue.Dequeue();
            if (!graph.TryGetValue(current, out var ways)) continue;
            foreach (var way in ways)
                if (!cameFrom.ContainsKey(way.Target))
                {
                    cameFrom[way.Target] = current;
                    queue.Enqueue(way.Target);
                }
        }
        if (!cameFrom.ContainsKey(to)) return null;

        var step = to;
        while (cameFrom[step] != from) step = cameFrom[step];

        var me = Game1.player.TilePoint;
        var best = graph[from].Where(w => w.Target == step)
            .OrderBy(w => Math.Abs(w.Tile.X - me.X) + Math.Abs(w.Tile.Y - me.Y))
            .First();
        via = Finder.PlaceName(Game1.getLocationFromName(step));

        // map-edge warps sit just off the map; keep the marker on it
        var back = Game1.player.currentLocation.map.GetLayer("Back");
        return new Point(Math.Clamp(best.Tile.X, 0, back.LayerWidth - 1), Math.Clamp(best.Tile.Y, 0, back.LayerHeight - 1));
    }

    // ---------------------------------------------------------------- drawing

    public void DrawWorld(SpriteBatch b, Theme theme)
    {
        if (_pointAt == null) return;
        var pos = Game1.GlobalToLocal(Game1.viewport, new Vector2(_pointAt.Value.X * 64, _pointAt.Value.Y * 64));
        float pulse = 0.5f + 0.5f * (float)Math.Sin(Game1.currentGameTime.TotalGameTime.TotalSeconds * 5);
        var rect = new Rectangle((int)pos.X, (int)pos.Y, 64, 64);
        b.Draw(Game1.staminaRect, rect, theme.Accent * (0.15f + 0.2f * pulse));
        Draw.Border(b, rect, theme.Accent, 4);
    }

    public void DrawHud(SpriteBatch b, Theme theme)
    {
        if (_target == null) return;
        int width = Game1.uiViewport.Width, height = Game1.uiViewport.Height;

        if (_pointAt != null)
        {
            var world = new Vector2(_pointAt.Value.X * 64 + 32, _pointAt.Value.Y * 64 + 32);
            var screen = Utility.ModifyCoordinatesForUIScale(Game1.GlobalToLocal(Game1.viewport, world));
            var player = Utility.ModifyCoordinatesForUIScale(Game1.GlobalToLocal(Game1.viewport, Game1.player.getStandingPosition()));
            bool onScreen = screen.X > 40 && screen.X < width - 40 && screen.Y > 90 && screen.Y < height - 120;
            float bob = (float)Math.Sin(Game1.currentGameTime.TotalGameTime.TotalSeconds * 6) * 6;
            if (onScreen)
                Draw.Arrow(b, screen + new Vector2(0, -70 + bob), MathHelper.PiOver2, theme.Accent, 1f);
            else
            {
                var dir = screen - player;
                if (dir != Vector2.Zero) dir.Normalize();
                var at = player + dir * (120 + bob);
                Draw.Arrow(b, at, (float)Math.Atan2(dir.Y, dir.X), theme.Accent, 1.1f);
            }
        }

        var text = Draw.Clean(_label);
        var size = Game1.smallFont.MeasureString(text);
        var box = new Rectangle((int)(width - size.X) / 2 - 16, 12, (int)size.X + 32, (int)size.Y + 16);
        Draw.Panel(b, box, theme);
        b.DrawString(Game1.smallFont, text, new Vector2(box.X + 16, box.Y + 10), theme.Text);
    }
}
