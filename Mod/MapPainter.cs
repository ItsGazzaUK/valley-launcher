using System.Text.Json;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using StardewValley;
using xTile;
using xTile.Tiles;

namespace ValleyFinder;

/// <summary>
/// Repaint any map: copy a square from anywhere and stamp it somewhere else, or rub scenery out.
/// The changes are kept as notes on the location in the save; the game's map files are never touched,
/// and removing the notes (or the mod) gives the original map back.
/// </summary>
public class MapPainter
{
    const string Key = "GazzaUK.ValleyFinder/Paint";

    /// <summary>Ground, solid things, and things drawn in front of the farmer.</summary>
    static readonly string[] Layers = { "Back", "Buildings", "Front" };

    /// <summary>One square: for each layer "sheet~number", "" for nothing there, or null to leave it alone.</summary>
    public bool Active { get; private set; }
    public string[] Brush { get; private set; }

    Map _map;
    string _applied = "";
    // the map's own tiles under each painted square, for this loaded copy of the map
    Dictionary<Point, Tile[]> _originals = new();
    readonly Stack<(string Location, Point At, string[] Before)> _undo = new();
    Point? _last;
    bool _stroke;

    public void Toggle()
    {
        Active = !Active;
        _last = null;
        Game1.playSound(Active ? "bigSelect" : "bigDeSelect");
    }

    public void Off() => Active = false;

    public void Reset()
    {
        Active = false;
        Brush = null;
        _map = null;
        _applied = "";
        _originals = new();
        _undo.Clear();
    }

    // ---------------------------------------------------------------- the notes in the save

    static Dictionary<string, string[]> Read(GameLocation location)
    {
        if (location.modData.TryGetValue(Key, out var text))
        {
            try { return JsonSerializer.Deserialize<Dictionary<string, string[]>>(text) ?? new(); }
            catch (JsonException) { }
        }
        return new();
    }

    static void Write(GameLocation location, Dictionary<string, string[]> cells)
    {
        if (cells.Count == 0) location.modData.Remove(Key);
        else location.modData[Key] = JsonSerializer.Serialize(cells);
    }

    static string Name(Point at) => $"{at.X},{at.Y}";

    public static int Count(GameLocation location) => Read(location).Count;

    // ---------------------------------------------------------------- painting

    static bool OnMap(Map map, Point at) => at.X >= 0 && at.Y >= 0 && at.X < map.Layers[0].LayerWidth && at.Y < map.Layers[0].LayerHeight;

    static Tile TileAt(Map map, string layer, Point at) => map.GetLayer(layer) is { } l && at.X < l.LayerWidth && at.Y < l.LayerHeight ? l.Tiles[at.X, at.Y] : null;

    static string Describe(Tile tile)
    {
        if (tile == null) return "";
        if (tile is AnimatedTile moving) tile = moving.TileFrames[0];
        return $"{tile.TileSheet.Id}~{tile.TileIndex}";
    }

    /// <summary>Remember what is on a square, ready to stamp elsewhere.</summary>
    public void Pick(Vector2 tile)
    {
        var map = Game1.currentLocation.map;
        var at = tile.ToPoint();
        if (!OnMap(map, at)) return;
        var brush = Layers.Select(layer => Describe(TileAt(map, layer, at))).ToArray();
        // never stamp a hole in the ground
        if (brush[0] == "") brush[0] = null;
        Brush = brush;
        Game1.playSound("dwop");
    }

    public void Paint(Vector2 tile)
    {
        if (Brush == null)
        {
            Game1.showRedMessage("Right click a square to copy it first.");
            return;
        }
        Change(tile, (string[])Brush.Clone());
    }

    /// <summary>Rub out the scenery on a square, leaving the ground.</summary>
    public void Erase(Vector2 tile) => Change(tile, new[] { null, "", "" });

    void Change(Vector2 tile, string[] cell)
    {
        var location = Game1.currentLocation;
        var at = tile.ToPoint();
        if (!OnMap(location.map, at)) return;
        var cells = Read(location);
        cells.TryGetValue(Name(at), out var before);
        if (before != null)
        {
            // keep what earlier painting did on layers this stroke leaves alone
            for (int i = 0; i < cell.Length; i++) cell[i] ??= before[i];
            if (cell.SequenceEqual(before)) return;
        }
        _undo.Push((location.NameOrUniqueName, at, before));
        cells[Name(at)] = cell;
        Write(location, cells);
        Sync();
        Game1.playSound("woodyStep");
    }

    public bool Undo()
    {
        var location = Game1.currentLocation;
        if (_undo.Count == 0 || _undo.Peek().Location != location.NameOrUniqueName) return false;
        var (_, at, before) = _undo.Pop();
        var cells = Read(location);
        if (before == null) cells.Remove(Name(at));
        else cells[Name(at)] = before;
        Write(location, cells);
        Sync();
        return true;
    }

    /// <summary>Give this location its original map back.</summary>
    public void Clear()
    {
        Game1.currentLocation.modData.Remove(Key);
        _undo.Clear();
        Sync();
    }

    /// <summary>
    /// Make the current map match its notes. Cheap when nothing changed, so it can run often: the game
    /// swaps in a fresh copy of a map at times (a new season, a rebuilt house), which needs painting again.
    /// </summary>
    public void Sync()
    {
        var location = Game1.currentLocation;
        if (location?.map == null) return;
        var map = location.map;
        location.modData.TryGetValue(Key, out var text);
        text ??= "";
        if (map == _map && text == _applied) return;
        if (map != _map) _originals = new();
        _map = map;
        _applied = text;
        var cells = Read(location);

        // put back anything no longer painted
        foreach (var (at, tiles) in _originals.Where(o => !cells.ContainsKey(Name(o.Key))).ToList())
        {
            for (int i = 0; i < Layers.Length; i++)
                if (map.GetLayer(Layers[i]) is { } layer) layer.Tiles[at.X, at.Y] = tiles[i];
            _originals.Remove(at);
        }

        foreach (var (name, cell) in cells)
        {
            var parts = name.Split(',');
            var at = new Point(int.Parse(parts[0]), int.Parse(parts[1]));
            if (!OnMap(map, at) || cell.Length != Layers.Length) continue;
            if (!_originals.ContainsKey(at)) _originals[at] = Layers.Select(l => TileAt(map, l, at)).ToArray();
            for (int i = 0; i < Layers.Length; i++)
            {
                if (map.GetLayer(Layers[i]) is not { } layer || at.X >= layer.LayerWidth || at.Y >= layer.LayerHeight) continue;
                if (cell[i] == null) layer.Tiles[at.X, at.Y] = _originals[at][i];
                else layer.Tiles[at.X, at.Y] = Make(map, layer, cell[i]);
            }
        }
    }

    static Tile Make(Map map, xTile.Layers.Layer layer, string spec)
    {
        int split = spec.LastIndexOf('~');
        if (split < 0 || !int.TryParse(spec[(split + 1)..], out int index)) return null;
        var id = spec[..split];
        var sheet = map.TileSheets.FirstOrDefault(s => s.Id == id);
        return sheet == null || index >= sheet.TileCount ? null : new StaticTile(layer, sheet, BlendMode.Alpha, index);
    }

    // ---------------------------------------------------------------- mouse and drawing

    /// <summary>The left button went down on the map: the start of a stroke.</summary>
    public void Press(Vector2 tile)
    {
        _stroke = true;
        _last = tile.ToPoint();
        Paint(tile);
    }

    /// <summary>While it stays down, paint each new square the mouse passes over.</summary>
    public void Drag(bool held, Vector2 tile)
    {
        if (!Active || !held)
        {
            _stroke = false;
            return;
        }
        if (!_stroke || Brush == null || _last == tile.ToPoint()) return;
        _last = tile.ToPoint();
        Paint(tile);
    }

    public void DrawCursor(SpriteBatch b, Vector2 tile, Color accent)
    {
        var corner = Game1.GlobalToLocal(Game1.viewport, tile * 64f);
        var box = new Rectangle((int)corner.X, (int)corner.Y, 64, 64);
        if (Brush != null)
            foreach (var spec in Brush)
            {
                if (string.IsNullOrEmpty(spec)) continue;
                int split = spec.LastIndexOf('~');
                var sheet = Game1.currentLocation.map.TileSheets.FirstOrDefault(s => s.Id == spec[..split]);
                if (sheet == null) continue;
                var bounds = sheet.GetTileImageBounds(int.Parse(spec[(split + 1)..]));
                b.Draw(Game1.content.Load<Texture2D>(sheet.ImageSource), box, new Rectangle(bounds.X, bounds.Y, bounds.Width, bounds.Height), Color.White * 0.75f);
            }
        ValleyFinder.Draw.Border(b, box, accent, 3);
    }
}
