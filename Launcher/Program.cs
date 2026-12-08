using System.Diagnostics;
using System.Runtime.InteropServices;
using Velopack;

namespace ValleyLauncher;

public static class Program
{
    [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr window);
    [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr window, int command);

    [STAThread]
    public static void Main(string[] args)
    {
        // Velopack goes first: it handles the installer's own hooks (shortcuts, uninstall, just-updated)
        VelopackApp.Build().Run();

        // one window at a time: clicking the icon again brings the open one forward
        using var only = new Mutex(true, "ValleyLauncher-" + Stable(Settings.DataFolder.ToLowerInvariant()), out bool first);
        if (!first)
        {
            var me = Process.GetCurrentProcess();
            foreach (var other in Process.GetProcessesByName(me.ProcessName))
                if (other.Id != me.Id && other.MainWindowHandle != IntPtr.Zero)
                {
                    ShowWindow(other.MainWindowHandle, 9); // restore if minimised
                    SetForegroundWindow(other.MainWindowHandle);
                }
            return;
        }

        var app = new App();
        app.InitializeComponent();
        app.Run();
    }

    static string Stable(string text)
        => Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(text)))[..16];
}
