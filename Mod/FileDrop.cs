using System.Collections.Concurrent;
using System.Runtime.InteropServices;

namespace ValleyFinder;

/// <summary>
/// Files dragged onto the game window. The game ignores them, so this asks SDL (the library the game
/// uses for its window) to pass them on.
/// </summary>
public class FileDrop
{
    const uint DropFile = 0x1000;

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    delegate int EventWatch(IntPtr userData, IntPtr sdlEvent);

    [DllImport("SDL2.dll", CallingConvention = CallingConvention.Cdecl)]
    static extern byte SDL_EventState(uint type, int state);

    [DllImport("SDL2.dll", CallingConvention = CallingConvention.Cdecl)]
    static extern void SDL_AddEventWatch(EventWatch filter, IntPtr userData);

    readonly ConcurrentQueue<string> _dropped = new();
    // held here so it isn't tidied away while SDL still calls it
    EventWatch _watch;

    public FileDrop(Action<string> warn)
    {
        try
        {
            _watch = Watch;
            SDL_AddEventWatch(_watch, IntPtr.Zero);
            // off by default; this also tells Windows the window accepts files
            SDL_EventState(DropFile, 1);
        }
        catch (Exception ex) { warn("Dragging pictures onto the game won't work here: " + ex.Message); }
    }

    int Watch(IntPtr userData, IntPtr sdlEvent)
    {
        try
        {
            if ((uint)Marshal.ReadInt32(sdlEvent) == DropFile)
            {
                // after the type and time comes the file's path
                var path = Marshal.PtrToStringUTF8(Marshal.ReadIntPtr(sdlEvent, 8));
                if (!string.IsNullOrEmpty(path)) _dropped.Enqueue(path);
            }
        }
        catch { /* never let an error out into the game's window handling */ }
        return 1;
    }

    /// <summary>Everything dropped since last asked.</summary>
    public List<string> Take()
    {
        var files = new List<string>();
        while (_dropped.TryDequeue(out var path)) files.Add(path);
        return files;
    }
}
