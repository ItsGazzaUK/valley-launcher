using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using StardewValley;
using StardewValley.Menus;

namespace ValleyFinder;

/// <summary>The picture follows the mouse: wheel resizes, left click drops it, right click or Esc cancels.</summary>
public class PlaceMenu : IClickableMenu
{
    readonly ModEntry _mod;
    readonly Picture _picture;
    readonly Placed _draft;
    /// <summary>Set when moving a picture that is already placed.</summary>
    readonly Placed _moving;

    public PlaceMenu(ModEntry mod, string file, bool onScreen, Placed moving = null)
    {
        _mod = mod;
        _moving = moving;
        _picture = mod.Pictures.Get(file);
        _draft = new Placed
        {
            File = file,
            Size = moving?.Size ?? (onScreen ? 200 : 3),
            Opacity = moving?.Opacity ?? 1f,
            Standing = moving?.Standing ?? false,
            Location = onScreen ? "" : Game1.currentLocation.NameOrUniqueName
        };
        Follow();
    }

    public bool Usable => _picture != null;
    public bool OnScreen => _draft.OnScreen;
    public Placed Moving => _moving;

    /// <summary>Move the draft under the mouse.</summary>
    void Follow()
    {
        if (_draft.OnScreen)
        {
            _draft.X = Math.Clamp(Game1.getMouseX(true) / (float)Game1.uiViewport.Width, 0f, 1f);
            _draft.Y = Math.Clamp(Game1.getMouseY(true) / (float)Game1.uiViewport.Height, 0f, 1f);
        }
        else
        {
            var cursor = _mod.Helper.Input.GetCursorPosition().AbsolutePixels;
            _draft.X = cursor.X;
            // the mouse holds the middle; the position stored is the bottom edge
            _draft.Y = cursor.Y + _draft.Size * 32f * _picture.Height / _picture.Width;
        }
    }

    public override void update(GameTime time)
    {
        base.update(time);
        Follow();
    }

    void Resize(int direction)
    {
        float factor = direction > 0 ? 1.1f : 1 / 1.1f;
        _draft.Size = _draft.OnScreen
            ? Math.Clamp(_draft.Size * factor, 32f, 1200f)
            : Math.Clamp(_draft.Size * factor, 0.5f, 30f);
        Follow();
    }

    public override void receiveScrollWheelAction(int direction) => Resize(direction);

    /// <summary>Change between lying on the map and being stuck to the screen. Not while moving one.</summary>
    internal void SwitchPlace()
    {
        if (_moving != null) return;
        bool toScreen = !_draft.OnScreen;
        _draft.Location = toScreen ? "" : Game1.currentLocation.NameOrUniqueName;
        _draft.Size = toScreen ? 200 : 3;
        Follow();
        Game1.playSound("smallSelect");
    }

    public override void receiveLeftClick(int x, int y, bool playSound = true) => Drop();

    internal void Drop()
    {
        if (_moving != null) _mod.Pictures.Remove(_moving);
        _mod.Pictures.Add(_draft);
        Game1.playSound("woodyStep");
        exitThisMenu(false);
    }

    public override void receiveRightClick(int x, int y, bool playSound = true) => Cancel();

    void Cancel()
    {
        Game1.playSound("cancel");
        exitThisMenu(false);
    }

    public override void receiveKeyPress(Keys key)
    {
        if (key == Keys.Escape) Cancel();
        else if (key == Keys.Space) SwitchPlace();
        else if (key is Keys.OemPlus or Keys.Add) Resize(1);
        else if (key is Keys.OemMinus or Keys.Subtract) Resize(-1);
    }

    public override void draw(SpriteBatch b)
    {
        if (_draft.OnScreen)
        {
            Pictures.DrawOnScreen(b, _picture, _draft);
            ValleyFinder.Draw.Border(b, Pictures.ScreenBox(_picture, _draft), _mod.Theme.Accent, 3);
        }
        else
        {
            // menus are drawn at UI scale, the world at zoom scale
            float zoom = Game1.options.zoomLevel / Game1.options.uiScale;
            var bottom = Utility.ModifyCoordinatesForUIScale(Game1.GlobalToLocal(Game1.viewport, new Vector2(_draft.X, _draft.Y)));
            int width = (int)(_draft.Size * 64 * zoom), height = (int)(width * _picture.Height / (float)_picture.Width);
            var box = new Rectangle((int)bottom.X - width / 2, (int)bottom.Y - height, width, height);
            b.Draw(_picture.Frame(), box, Color.White * (_draft.Opacity * 0.85f));
            ValleyFinder.Draw.Border(b, box, _mod.Theme.Accent, 3);
        }

        var help = "Left click: put it here    Mouse wheel or + / -: size    Right click: cancel"
            + (_moving != null ? "" : _draft.OnScreen ? "    Space: on the map" : "    Space: on my screen");
        var size = Game1.smallFont.MeasureString(help);
        var banner = new Rectangle((int)(Game1.uiViewport.Width - size.X) / 2 - 16, 12, (int)size.X + 32, (int)size.Y + 16);
        ValleyFinder.Draw.Panel(b, banner, _mod.Theme);
        b.DrawString(Game1.smallFont, help, new Vector2(banner.X + 16, banner.Y + 10), _mod.Theme.Text);
        drawMouse(b);
    }
}
