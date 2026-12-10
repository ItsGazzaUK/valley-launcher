#if SELFTEST
// Developer-only: dropping files on the window (VALLEYFINDER_DROP=1 runs only this). A real Windows
// drop message is posted to the game's own window, so everything but the mouse gesture is exercised.
using System.Runtime.InteropServices;
using System.Text;
using StardewValley;

namespace ValleyFinder;

public partial class ModEntry
{
    [DllImport("user32.dll")] static extern bool EnumWindows(WindowFound callback, IntPtr data);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr window, out uint process);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr window, StringBuilder name, int max);
    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")] static extern IntPtr GetWindowLong(IntPtr window, int index);
    [DllImport("user32.dll")] static extern bool PostMessage(IntPtr window, uint message, IntPtr wide, IntPtr narrow);
    [DllImport("kernel32.dll")] static extern IntPtr GlobalAlloc(uint flags, UIntPtr bytes);
    [DllImport("kernel32.dll")] static extern IntPtr GlobalLock(IntPtr memory);
    [DllImport("kernel32.dll")] static extern bool GlobalUnlock(IntPtr memory);
    delegate bool WindowFound(IntPtr window, IntPtr data);

    static IntPtr GameWindow()
    {
        var found = IntPtr.Zero;
        EnumWindows((window, _) =>
        {
            GetWindowThreadProcessId(window, out uint process);
            var name = new StringBuilder(64);
            GetClassName(window, name, 64);
            if (process == Environment.ProcessId && name.ToString() == "SDL_app") found = window;
            return found == IntPtr.Zero;
        }, IntPtr.Zero);
        return found;
    }

    /// <summary>What Explorer sends when files are let go over a window.</summary>
    static bool DropOnGame(params string[] paths)
    {
        var text = Encoding.Unicode.GetBytes(string.Join("\0", paths) + "\0\0");
        var memory = GlobalAlloc(0x42, (UIntPtr)(20 + text.Length));
        var at = GlobalLock(memory);
        Marshal.WriteInt32(at, 20);      // where the names start
        Marshal.WriteInt32(at, 16, 1);   // they are wide characters
        Marshal.Copy(text, 0, at + 20, text.Length);
        GlobalUnlock(memory);
        return PostMessage(GameWindow(), 0x233 /* WM_DROPFILES */, memory, IntPtr.Zero);
    }

    List<Action> DropSteps()
    {
        var steps = new List<Action>();
        void Expect(string name, bool ok, string extra = "") => Log($"{(ok ? "ok  " : "FAIL")} {name} {extra}");
        void Wait(int n) { for (int i = 0; i < n; i++) steps.Add(() => { }); }
        var source = Path.Combine(_out, "from my pc");
        string Make(string name, Microsoft.Xna.Framework.Color colour)
        {
            Directory.CreateDirectory(source);
            var path = Path.Combine(source, name);
            if (name.EndsWith(".txt")) { File.WriteAllText(path, "not a picture"); return path; }
            using var texture = new Microsoft.Xna.Framework.Graphics.Texture2D(Game1.graphics.GraphicsDevice, 64, 64);
            texture.SetData(Enumerable.Repeat(colour, 64 * 64).ToArray());
            using var file = File.Create(path);
            texture.SaveAsPng(file, 64, 64);
            return path;
        }
        bool Has(string name) => File.Exists(Path.Combine(Pictures.Folder, name));

        steps.Add(() =>
        {
            var window = GameWindow();
            Expect("window found", window != IntPtr.Zero);
            Expect("Windows is told it accepts files", (GetWindowLong(window, -20).ToInt64() & 0x10) != 0);
            // from the Pictures tab, a name with a space and an accent
            Game1.activeClickableMenu = new FinderMenu(this, Tab.Pictures);
            Expect("drop sent", DropOnGame(Make("café star.png", Microsoft.Xna.Framework.Color.HotPink)));
        });
        Wait(2);
        steps.Add(() =>
        {
            Expect("copied into the folder", Has("café star.png"), Pictures.Folder);
            Expect("held ready to place on the map", Game1.activeClickableMenu is PlaceMenu { OnScreen: false }, Game1.activeClickableMenu?.GetType().Name);
            ((PlaceMenu)Game1.activeClickableMenu).receiveKeyPress(Microsoft.Xna.Framework.Input.Keys.Space);
            Expect("space puts it on the screen instead", ((PlaceMenu)Game1.activeClickableMenu).OnScreen);
            ((PlaceMenu)Game1.activeClickableMenu).receiveKeyPress(Microsoft.Xna.Framework.Input.Keys.Space);
            Render2("drop-placing", Game1.activeClickableMenu);
        });
        steps.Add(() =>
        {
            int before = Pictures.World.Count;
            ((PlaceMenu)Game1.activeClickableMenu).Drop();
            Expect("one click puts it in the game", Pictures.World.Count == before + 1 && Game1.activeClickableMenu == null);
        });
        // while just playing, several files and one that isn't a picture
        steps.Add(() => DropOnGame(Make("one.png", Microsoft.Xna.Framework.Color.Gold), Make("two.png", Microsoft.Xna.Framework.Color.Teal), Make("notes.txt", default)));
        Wait(2);
        steps.Add(() =>
        {
            Expect("both pictures added, the text file not", Has("one.png") && Has("two.png") && !Has("notes.txt"));
            Expect("first one held ready", Game1.activeClickableMenu is PlaceMenu);
            Game1.activeClickableMenu = null;
        });
        steps.Add(() => { Game1.activeClickableMenu = new StardewValley.Menus.GameMenu(); DropOnGame(Make("three.png", Microsoft.Xna.Framework.Color.Navy)); });
        Wait(2);
        steps.Add(() =>
        {
            Expect("with the inventory open it's only added", Has("three.png") && Game1.activeClickableMenu is StardewValley.Menus.GameMenu);
            Game1.activeClickableMenu = null;
            DropOnGame(Make("only.txt", default));
        });
        Wait(2);
        steps.Add(() => Expect("a non-picture is turned away", !Has("only.txt") && Game1.activeClickableMenu == null));
        steps.Add(() =>
        {
            Render("drop-tab", new FinderMenu(this, Tab.Pictures));
            Game1.keyboardDispatcher.Subscriber = null;
        });
        return steps;
    }
}
#endif
