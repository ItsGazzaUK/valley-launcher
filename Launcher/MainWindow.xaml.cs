using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;

namespace ValleyLauncher;

public partial class MainWindow : Window
{
    static readonly (string Name, string Panel, string Accent, string Text)[] Themes =
    {
        ("Neon Purple", "1A1230", "B061FF", "F4EEFF"),
        ("Farm Wood", "3E2415", "FFC857", "FFF3DC"),
        ("Rose Pink", "FFE9F2", "D6428A", "4A1C34"),
        ("Ocean", "0C2436", "3FC1E8", "E6F7FF"),
        ("Forest", "14281C", "7BD66B", "EEF9EA"),
        ("Midnight", "0E0E12", "FF5A5F", "F2F2F2"),
        ("Cloud", "F4F6FA", "3867D6", "1E272E")
    };

    [System.Runtime.InteropServices.DllImport("dwmapi.dll")]
    static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);

    readonly Settings _settings = Settings.Load();
    readonly Updater _updater = new();
    ModLibrary _library;
    List<ModFolder> _mods = new();

    static string SavesFolder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "StardewValley", "Saves");
    static string LogFile => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "StardewValley", "ErrorLogs", "SMAPI-latest.txt");
    static string BackupFolder => Path.Combine(Settings.DataFolder, "backups");
    // the same place the mod looks: next to the saves, so updates never remove them
    static string PicturesFolder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "StardewValley", "ValleyFinderPictures");

    public MainWindow()
    {
        InitializeComponent();
        ApplyTheme(_settings.Theme);
        BuildThemeButtons();
        BackupCheck.IsChecked = _settings.BackupBeforePlay;
        CloseCheck.IsChecked = _settings.CloseAfterPlay;

        var testGame = Environment.GetEnvironmentVariable("VALLEYLAUNCHER_GAME");
        var game = !string.IsNullOrEmpty(testGame) ? testGame
            : File.Exists(Path.Combine(_settings.GamePath, "Stardew Valley.dll")) ? _settings.GamePath
            : Settings.FindGame();
        UseGame(game);

        VersionText.Text = "v" + _updater.Version;
        SourceInitialized += (_, _) => ColourTitleBar();
        Loaded += async (_, _) => await CheckForUpdates(false);
        RestorePlace();
        Closing += (_, _) => RememberPlace();

#if SELFTEST
        // the update test runs off screen so it never steals focus
        if (Environment.GetEnvironmentVariable("VALLEYLAUNCHER_AUTOUPDATE") == "1")
        {
            ShowActivated = false;
            ShowInTaskbar = false;
            WindowStartupLocation = WindowStartupLocation.Manual;
            Left = -4000;
        }
#endif

#if SELFTEST
        var deleteShot = Environment.GetEnvironmentVariable("VALLEYLAUNCHER_SHOTDELETE");
        if (!string.IsNullOrEmpty(deleteShot))
            ContentRendered += (_, _) => Dispatcher.BeginInvoke(() => ScreenshotDelete(deleteShot), System.Windows.Threading.DispatcherPriority.ApplicationIdle);
#endif

        // developer-only: draw the window to a picture and quit
        var shot = Environment.GetEnvironmentVariable("VALLEYLAUNCHER_SHOT");
        if (!string.IsNullOrEmpty(shot))
        {
            ShowActivated = false;
            ShowInTaskbar = false;
            WindowStartupLocation = WindowStartupLocation.Manual;
            Left = -4000;
            ContentRendered += (_, _) => Dispatcher.BeginInvoke(() => { Screenshot(shot); Close(); }, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
        }
    }

    void UseGame(string path)
    {
        _library = new ModLibrary(path ?? "", BackupFolder);
        GameText.Text = !_library.HasGame ? "Stardew Valley not found - use \"Choose game folder\""
            : !_library.HasSmapi ? path + "   -   SMAPI is not installed yet"
            : path + "   -   SMAPI ready";
        PlayButton.IsEnabled = _library.HasGame && _library.HasSmapi;
        ChannelBox.Text = "";
        var finderNews = UpdateFinder();
        Reload(null);
        ShowFinder();
        if (finderNews != null) StatusText.Text = finderNews + "\n" + StatusText.Text;
        ShowChannel();
    }

    void ShowChannel()
    {
        var config = _library.HasGame ? _library.FinderConfig() : null;
        ChannelBox.Text = ModLibrary.ReadChannel(config);
        ChannelButton.IsEnabled = config != null;
        ChannelText.Text = config == null ? "Valley Finder isn't installed in this Mods folder." : "";
    }

    // ---------------------------------------------------------------- the bundled mod

    /// <summary>An installed Valley Finder is brought up to date without asking; a missing one waits for the button.</summary>
    string UpdateFinder()
    {
        if (!_library.HasGame || GameRunning()) return null;
        try
        {
            var (state, installed, available) = FinderInstaller.Check(_library, FinderInstaller.BundledFolder);
            if (state != FinderState.Outdated) return null;
            var result = FinderInstaller.Install(_library, FinderInstaller.BundledFolder);
            return result.Installed ? $"Valley Finder updated from {installed} to {available}. Your settings were kept."
                : "Valley Finder couldn't be updated: " + result.Message;
        }
        catch (Exception ex) { return "Valley Finder couldn't be updated: " + ex.Message; }
    }

    void ShowFinder()
    {
        SmapiButton.Visibility = _library.HasGame && !_library.HasSmapi ? Visibility.Visible : Visibility.Collapsed;
        RepairButton.IsEnabled = _library.HasGame;
        FinderButton.Visibility = Visibility.Collapsed;
        if (!_library.HasGame) { FinderText.Text = "Choose your game folder first."; return; }
        var (state, installed, available) = FinderInstaller.Check(_library, FinderInstaller.BundledFolder);
        if (state == FinderState.Missing)
        {
            FinderText.Text = "Find people, items and places in game, with Twitch chat commands. Not installed yet.";
            FinderButton.Visibility = Visibility.Visible;
        }
        else if (state == FinderState.Outdated)
        {
            FinderText.Text = $"Version {installed} installed, {available} is ready. Close the game first.";
            FinderButton.Content = "Update it";
            FinderButton.Visibility = Visibility.Visible;
        }
        else FinderText.Text = installed == null ? "Not installed." : $"Version {installed} installed. Press F7 in game.";
        // one button at a time: installing SMAPI brings the finder with it
        if (!_library.HasSmapi) FinderButton.Visibility = Visibility.Collapsed;
        if (!_library.HasSmapi) FinderText.Text += "\nSMAPI is needed to run mods.";
    }

    void OnInstallFinder(object sender, RoutedEventArgs e)
    {
        ImportResult result = null;
        Change(() => result = FinderInstaller.Install(_library, FinderInstaller.BundledFolder), "Working...");
        if (result == null) return;
        ShowFinder();
        ShowChannel();
        StatusText.Text = result.Installed ? "Valley Finder is installed." : "Couldn't install it: " + result.Message;
    }

    // ---------------------------------------------------------------- SMAPI

    async void OnInstallSmapi(object sender, RoutedEventArgs e)
    {
        if (!_library.HasGame) return;
        if (GameRunning()) { StatusText.Text = "Close Stardew Valley first."; return; }
        var game = _library.GamePath;
        bool addFinder = FinderInstaller.Check(_library, FinderInstaller.BundledFolder).State == FinderState.Missing;
        try
        {
            IsEnabled = false;
            StatusText.Text = "Asking smapi.io's GitHub page for the latest version...";
            var release = await SmapiInstaller.Latest();
            IsEnabled = true;

            var question = string.Join(Environment.NewLine + Environment.NewLine,
                $"Download SMAPI {release.Version} ({release.Size / 1_000_000} MB) from its official GitHub page and install it into:",
                game,
                "A black installer window opens for a moment." + (addFinder ? " Valley Finder is added afterwards." : ""),
                "SMAPI is made by Pathoschild (smapi.io).");
            if (MessageBox.Show(this, question, "Install SMAPI", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
            {
                StatusText.Text = "Nothing was installed.";
                return;
            }

            IsEnabled = false;
            await SmapiInstaller.Install(release, game, message => Dispatcher.Invoke(() => StatusText.Text = message));
            string extra = "";
            if (addFinder)
            {
                var result = FinderInstaller.Install(_library, FinderInstaller.BundledFolder);
                extra = result.Installed ? " Valley Finder is installed too." : " Valley Finder couldn't be added: " + result.Message;
            }
            UseGame(game);
            StatusText.Text = $"SMAPI {release.Version} is installed.{extra} Press PLAY STARDEW.";
        }
        catch (Exception ex)
        {
            StatusText.Text = "Couldn't install SMAPI: " + ex.Message + "  You can also install it by hand from smapi.io.";
        }
        finally { IsEnabled = true; }
    }

    // ---------------------------------------------------------------- app updates and window

    async Task CheckForUpdates(bool tell)
    {
        var message = await _updater.CheckAsync();
        if (_updater.PendingVersion != null)
        {
            UpdateText.Text = $"Version {_updater.PendingVersion} of Valley Launcher is ready.";
            UpdateBar.Visibility = Visibility.Visible;
        }
        if (tell) StatusText.Text = message;
#if SELFTEST
        if (_updater.PendingVersion != null && Environment.GetEnvironmentVariable("VALLEYLAUNCHER_AUTOUPDATE") == "1")
            OnUpdate(this, null);
#endif
    }

    async void OnCheckUpdates(object sender, RoutedEventArgs e)
    {
        StatusText.Text = "Checking...";
        await CheckForUpdates(true);
    }

    async void OnUpdate(object sender, RoutedEventArgs e)
    {
        UpdateButton.IsEnabled = false;
        try
        {
            await _updater.InstallAsync(percent => Dispatcher.Invoke(() => UpdateText.Text = $"Downloading the update... {percent}%"));
        }
        catch (Exception ex)
        {
            UpdateText.Text = "The update failed: " + ex.Message;
            UpdateButton.IsEnabled = true;
        }
    }

    /// <summary>Windows 11 lets the title bar match the theme; older versions ignore this.</summary>
    void ColourTitleBar()
    {
        var handle = new System.Windows.Interop.WindowInteropHelper(this).Handle;
        if (handle == IntPtr.Zero || FindResource("Panel") is not SolidColorBrush panel || FindResource("Text") is not SolidColorBrush text) return;
        int Ref(Color c) => c.R | c.G << 8 | c.B << 16;
        int dark = 0.299 * panel.Color.R + 0.587 * panel.Color.G + 0.114 * panel.Color.B < 128 ? 1 : 0;
        int caption = Ref(panel.Color), words = Ref(text.Color);
        DwmSetWindowAttribute(handle, 20, ref dark, 4);
        DwmSetWindowAttribute(handle, 35, ref caption, 4);
        DwmSetWindowAttribute(handle, 36, ref words, 4);
    }

    void RestorePlace()
    {
        if (_settings.Window is not { Length: 4 } w) return;
        // ignore a position from a screen that's no longer there
        bool visible = w[0] + 100 < SystemParameters.VirtualScreenLeft + SystemParameters.VirtualScreenWidth && w[0] + w[2] - 100 > SystemParameters.VirtualScreenLeft
                       && w[1] >= SystemParameters.VirtualScreenTop && w[1] + 50 < SystemParameters.VirtualScreenTop + SystemParameters.VirtualScreenHeight;
        if (!visible) return;
        WindowStartupLocation = WindowStartupLocation.Manual;
        Left = w[0]; Top = w[1]; Width = w[2]; Height = w[3];
    }

    void RememberPlace()
    {
        if (WindowState != WindowState.Normal || Environment.GetEnvironmentVariable("VALLEYLAUNCHER_SHOT") != null) return;
        _settings.Window = new[] { Left, Top, ActualWidth, ActualHeight };
        _settings.Save();
    }

    // ---------------------------------------------------------------- list

    void Reload(string status)
    {
        _mods = _library.HasGame ? _library.Scan() : new List<ModFolder>();
        var skipped = _library.HasGame ? ModLibrary.SkippedLastRun(LogFile) : new List<string>();
        // mark mods SMAPI refused for reasons this app can't see, such as being too old for the game
        foreach (var mod in _mods.Where(m => m.Enabled && m.Problems.Count == 0))
            if (skipped.Any(s => mod.Mods.Any(x => System.Text.RegularExpressions.Regex.IsMatch(s,
                    "^" + System.Text.RegularExpressions.Regex.Escape(x.Name) + @" \d\S* because ", System.Text.RegularExpressions.RegexOptions.IgnoreCase))))
                mod.Problems.Add("SMAPI skipped this last time you played - it may need an update");
        ShowMods();
        ShowProfiles();
        DeleteButton.IsEnabled = _mods.Any(m => !m.BuiltIn && !m.Mine);
        if (status == null)
        {
            status = $"{_mods.Count(m => m.Enabled)} of {_mods.Count} mod folders are on.";
            if (skipped.Count > 0)
                status += "\nLast time you played, SMAPI skipped: " + string.Join("   |   ", skipped.Select(s => Shorten(s, 140)));
        }
        StatusText.Text = status;
    }

    static string Shorten(string text, int max) => text.Length <= max ? text : text[..max].TrimEnd() + "...";

    void ShowMods()
    {
        var query = SearchBox.Text.Trim();
        ModList.Items.Clear();
        foreach (var mod in _mods.Where(m => query == "" || m.Name.Contains(query, StringComparison.OrdinalIgnoreCase)
                     || m.Key.Contains(query, StringComparison.OrdinalIgnoreCase)
                     || m.Mods.Any(x => x.Name.Contains(query, StringComparison.OrdinalIgnoreCase) || x.Author.Contains(query, StringComparison.OrdinalIgnoreCase)))
                     .OrderByDescending(m => m.Enabled && m.Problems.Count > 0).ThenBy(m => m.Name, StringComparer.OrdinalIgnoreCase))
            ModList.Items.Add(Row(mod));
        if (ModList.Items.Count == 0)
            ModList.Items.Add(Label(query == "" ? "No mods yet. Add a zip or drag one in." : "No mods match that search.", "Faded"));
    }

    static TextBlock Label(string text, string brush, double size = 14)
    {
        var block = new TextBlock { Text = text, FontSize = size, TextWrapping = TextWrapping.Wrap };
        block.SetResourceReference(TextBlock.ForegroundProperty, brush);
        return block;
    }

    Border Row(ModFolder mod)
    {
        var toggle = new CheckBox { IsChecked = mod.Enabled, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 12, 0), IsEnabled = !mod.BuiltIn };
        toggle.Click += (_, _) => Change(() => _library.SetEnabled(mod, toggle.IsChecked == true),
            $"{mod.Name} is now {(toggle.IsChecked == true ? "ON" : "OFF")}.");

        var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        var title = Label(mod.Name, mod.Enabled ? "Text" : "Faded");
        title.FontWeight = FontWeights.SemiBold;
        text.Children.Add(title);
        var first = mod.Mods.FirstOrDefault();
        var info = first == null ? mod.Key : $"v{first.Version}  by {first.Author}" + (mod.BuiltIn ? "  (comes with SMAPI)" : "");
        text.Children.Add(Label(info, "Faded", 12));
        foreach (var problem in mod.Problems)
        {
            var warning = Label("! " + problem, "Accent", 12);
            warning.FontWeight = FontWeights.SemiBold;
            text.Children.Add(warning);
        }

        var remove = new Button { Content = "Remove", Margin = new Thickness(8, 0, 0, 0), Padding = new Thickness(10, 4, 10, 4), VerticalAlignment = VerticalAlignment.Center, IsEnabled = !mod.BuiltIn };
        remove.Click += (_, _) =>
        {
            if (MessageBox.Show(this, $"Remove {mod.Name}?\n\nIt is moved to the launcher's backup folder, not deleted.", "Remove mod",
                    MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
            Change(() => _library.MoveToBackup(mod.Path, "removed"), mod.Name + " moved to the backup folder.");
        };

        var grid = new DockPanel();
        DockPanel.SetDock(toggle, Dock.Left);
        DockPanel.SetDock(remove, Dock.Right);
        grid.Children.Add(toggle);
        grid.Children.Add(remove);
        grid.Children.Add(text);

        var row = new Border { CornerRadius = new CornerRadius(8), Padding = new Thickness(12, 8, 10, 8), Margin = new Thickness(0, 0, 6, 6), Child = grid, ToolTip = first?.Description is { Length: > 0 } d ? d : null };
        row.SetResourceReference(Border.BackgroundProperty, "Soft");
        return row;
    }

    static bool GameRunning()
        => Process.GetProcessesByName("StardewModdingAPI").Length > 0 || Process.GetProcessesByName("Stardew Valley").Length > 0;

    /// <summary>Every change to the Mods folder goes through here.</summary>
    void Change(Action action, string done)
    {
        if (GameRunning())
        {
            Reload("Close Stardew Valley first - mods can't be changed while it's running.");
            return;
        }
        try { action(); Reload(done); }
        catch (Exception ex) { Reload("Couldn't do that: " + ex.Message); }
    }

    void OnSearch(object sender, TextChangedEventArgs e)
    {
        SearchHint.Visibility = SearchBox.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        if (_library != null) ShowMods();
    }

    void OnRefresh(object sender, RoutedEventArgs e) => Reload(null);
    void OnAllOn(object sender, RoutedEventArgs e) => ApplySet(_mods.Select(m => m.Key).ToList(), "Everything is on.");
    void OnAllOff(object sender, RoutedEventArgs e) => ApplySet(new List<string>(), "Everything is off, apart from SMAPI's own two helpers.");

    void ApplySet(List<string> keys, string done)
    {
        if (!_library.HasGame) return;
        var errors = new List<string>();
        Change(() => errors = _library.Apply(keys), done);
        if (errors.Count > 0) StatusText.Text = "Some couldn't be changed: " + string.Join("; ", errors);
    }

    void OnDeleteOthers(object sender, RoutedEventArgs e)
    {
        if (!_library.HasGame) return;
        if (GameRunning()) { StatusText.Text = "Close Stardew Valley first."; return; }
        Reload(null); // what's really there now
        var others = _mods.Where(m => !m.BuiltIn && !m.Mine).ToList();
        if (others.Count == 0) return;

        var window = new DeleteModsWindow(others) { Owner = this };
        if (window.ShowDialog() != true) return;
        var chosen = window.Chosen;
        var what = chosen.Count == 1 ? chosen[0].Name : $"{chosen.Count} mods";
        if (MessageBox.Show(this, $"Delete {what}?\n\nThey go to the Windows Recycle Bin.", "Delete mods",
                MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes) return;

        var errors = new List<string>();
        Change(() => errors = _library.Delete(chosen), $"Deleted {what}. Find them in the Recycle Bin if you want them back.");
        if (errors.Count > 0) StatusText.Text = "Some couldn't be deleted: " + string.Join("; ", errors);
    }

    // ---------------------------------------------------------------- adding mods

    void OnAddZip(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog { Filter = "Mod zip files (*.zip)|*.zip", Multiselect = true, Title = "Choose mod downloads" };
        if (dialog.ShowDialog(this) == true) ImportPaths(dialog.FileNames);
    }

    void OnAddFolder(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFolderDialog { Title = "Choose a mod folder, or a folder full of mods (like an old Mods folder)" };
        if (dialog.ShowDialog(this) == true) ImportPaths(new[] { dialog.FolderName });
    }

    void OnDragOver(object sender, DragEventArgs e)
    {
        e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }

    void OnDrop(object sender, DragEventArgs e)
    {
        if (e.Data.GetData(DataFormats.FileDrop) is not string[] paths) return;
        var pictures = paths.Where(ModLibrary.IsPicture).ToList();
        var mods = paths.Except(pictures).ToArray();
        if (mods.Length > 0) ImportPaths(mods);
        if (pictures.Count > 0) AddPictures(pictures);
    }

    async void ImportPaths(string[] paths)
    {
        if (!_library.HasGame) return;
        if (GameRunning()) { StatusText.Text = "Close Stardew Valley first."; return; }
        var sources = paths.SelectMany(ModLibrary.Sources).Distinct().ToList();
        if (sources.Count == 0) { StatusText.Text = "No SMAPI mods or zips found there."; return; }
        if (sources.Count > 1 && MessageBox.Show(this, $"Copy {sources.Count} mods into your Mods folder?\n\nThe originals stay where they are.",
                "Add mods", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;

        IsEnabled = false;
        StatusText.Text = "Copying...";
        var library = _library;
        var results = await Task.Run(() => sources.Select(s => library.Import(s, question => Dispatcher.Invoke(() =>
            MessageBox.Show(this, question, "Update mod", MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes))).ToList());
        IsEnabled = true;

        var skipped = results.Where(r => !r.Installed).ToList();
        ShowFinder();
        Reload($"Added {results.Count - skipped.Count} of {results.Count}."
               + (skipped.Count > 0 ? "\n" + string.Join("   |   ", skipped.Take(6).Select(r => $"{r.Source}: {r.Message}")) : ""));
    }

    // ---------------------------------------------------------------- game pictures

    void OnAddPictures(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog { Filter = "Pictures (*.png;*.jpg;*.jpeg;*.gif;*.bmp;*.webp)|*.png;*.jpg;*.jpeg;*.gif;*.bmp;*.webp", Multiselect = true, Title = "Choose pictures for the game" };
        if (dialog.ShowDialog(this) == true) AddPictures(dialog.FileNames);
    }

    void AddPictures(IEnumerable<string> files)
    {
        try
        {
            var (added, there) = ModLibrary.AddPictures(files, PicturesFolder);
            StatusText.Text = $"Added {added} picture{(added == 1 ? "" : "s")}." + (there > 0 ? $" {there} already there." : "")
                              + " In game press F7, then Pictures (Look for new ones if the game is open).";
        }
        catch (Exception ex) { StatusText.Text = "Couldn't add the pictures: " + ex.Message; }
    }

    void OnOpenPictures(object sender, RoutedEventArgs e)
    {
        Directory.CreateDirectory(PicturesFolder);
        Open(PicturesFolder);
    }

    // ---------------------------------------------------------------- profiles, Twitch, colours

    void ShowProfiles()
    {
        ProfilePanel.Children.Clear();
        foreach (var (name, keys) in _settings.Profiles.OrderBy(p => p.Key))
        {
            var button = new Button { Content = name, ToolTip = $"{keys.Count} mod folders on. Right-click to delete this profile." };
            button.Click += (_, _) => ApplySet(keys, $"Profile \"{name}\" loaded.");
            button.MouseRightButtonUp += (_, _) =>
            {
                if (MessageBox.Show(this, $"Delete the profile \"{name}\"? Your mods aren't touched.", "Profile",
                        MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
                _settings.Profiles.Remove(name);
                _settings.Save();
                ShowProfiles();
            };
            ProfilePanel.Children.Add(button);
        }
    }

    void OnSaveProfile(object sender, RoutedEventArgs e)
    {
        var name = ProfileBox.Text.Trim();
        if (name == "") { StatusText.Text = "Type a name for the profile first."; return; }
        _settings.Profiles[name] = _mods.Where(m => m.Enabled).Select(m => m.Key).ToList();
        _settings.Save();
        ProfileBox.Text = "";
        ShowProfiles();
        StatusText.Text = $"Saved profile \"{name}\".";
    }

    void OnSaveChannel(object sender, RoutedEventArgs e)
    {
        var channel = ChannelBox.Text.Trim().ToLowerInvariant();
        int at = channel.IndexOf("twitch.tv/", StringComparison.Ordinal);
        if (at >= 0) channel = channel[(at + 10)..];
        channel = channel.TrimStart('#', '@').Split('/', '?')[0];
        if (channel != "" && !System.Text.RegularExpressions.Regex.IsMatch(channel, "^[a-z0-9_]{3,25}$"))
        {
            ChannelText.Text = "That doesn't look like a channel name.";
            return;
        }
        var config = _library.FinderConfig();
        if (config == null) return;
        if (GameRunning()) { ChannelText.Text = "The game is running - change it on the Twitch tab in game instead."; return; }
        ModLibrary.WriteChannel(config, channel);
        ChannelBox.Text = channel;
        ChannelText.Text = channel == "" ? "Cleared." : "Saved. The game will connect to #" + channel + ".";
    }

    void BuildThemeButtons()
    {
        foreach (var theme in Themes)
        {
            var button = new Button
            {
                Width = 34, Height = 34, Padding = new Thickness(0), ToolTip = theme.Name,
                Content = new System.Windows.Shapes.Ellipse { Width = 18, Height = 18, Fill = new SolidColorBrush(Parse(theme.Accent)), Stroke = new SolidColorBrush(Parse(theme.Panel)), StrokeThickness = 4 }
            };
            button.Click += (_, _) => { _settings.Theme = theme.Name; _settings.Save(); ApplyTheme(theme.Name); ColourTitleBar(); };
            ThemePanel.Children.Add(button);
        }
    }

    static Color Parse(string hex) => (Color)ColorConverter.ConvertFromString("#" + hex);

    static Color Mix(Color a, Color b, double t) => Color.FromRgb(
        (byte)(a.R + (b.R - a.R) * t), (byte)(a.G + (b.G - a.G) * t), (byte)(a.B + (b.B - a.B) * t));

    static void ApplyTheme(string name)
    {
        var theme = Themes.FirstOrDefault(t => t.Name == name);
        if (theme.Name == null) theme = Themes[0];
        Color panel = Parse(theme.Panel), accent = Parse(theme.Accent), text = Parse(theme.Text);
        var r = Application.Current.Resources;
        r["Panel"] = new SolidColorBrush(panel);
        r["Soft"] = new SolidColorBrush(Mix(panel, text, 0.10));
        r["Accent"] = new SolidColorBrush(accent);
        r["Text"] = new SolidColorBrush(text);
        r["Faded"] = new SolidColorBrush(Mix(text, panel, 0.35));
        bool light = 0.299 * accent.R + 0.587 * accent.G + 0.114 * accent.B > 140;
        r["OnAccent"] = new SolidColorBrush(light ? Color.FromRgb(20, 16, 28) : Colors.White);
    }

    // ---------------------------------------------------------------- play and saves

    void OnOption(object sender, RoutedEventArgs e)
    {
        _settings.BackupBeforePlay = BackupCheck.IsChecked == true;
        _settings.CloseAfterPlay = CloseCheck.IsChecked == true;
        _settings.Save();
    }

    async void OnPlay(object sender, RoutedEventArgs e)
    {
        if (GameRunning()) { StatusText.Text = "Stardew Valley is already running."; return; }
        PlayButton.IsEnabled = false;
        try
        {
            if (_settings.BackupBeforePlay)
            {
                StatusText.Text = "Backing up your saves...";
                try { await Task.Run(() => ModLibrary.BackupSaves(SavesFolder, Path.Combine(BackupFolder, "saves"))); }
                catch (Exception ex)
                {
                    if (MessageBox.Show(this, "The save backup failed: " + ex.Message + "\n\nPlay anyway?", "Backup",
                            MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
                }
            }
            var game = _library.GamePath;
            Process.Start(new ProcessStartInfo(Path.Combine(game, "StardewModdingAPI.exe")) { WorkingDirectory = game, UseShellExecute = true });
            StatusText.Text = "Starting Stardew Valley with SMAPI... have fun!";
            if (_settings.CloseAfterPlay) Close();
            else await Task.Delay(8000); // stops a double click starting two copies
        }
        catch (Exception ex) { StatusText.Text = "Couldn't start the game: " + ex.Message; }
        finally { PlayButton.IsEnabled = true; }
    }

    async void OnBackup(object sender, RoutedEventArgs e)
    {
        try
        {
            var file = await Task.Run(() => ModLibrary.BackupSaves(SavesFolder, Path.Combine(BackupFolder, "saves")));
            StatusText.Text = file == null ? "No saves to back up yet." : "Saves backed up to " + file;
        }
        catch (Exception ex) { StatusText.Text = "Backup failed: " + ex.Message; }
    }

    static void Open(string path) => Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });

    void OnOpenMods(object sender, RoutedEventArgs e)
    {
        if (Directory.Exists(_library.ModsPath)) Open(_library.ModsPath);
    }

    void OnOpenBackups(object sender, RoutedEventArgs e)
    {
        Directory.CreateDirectory(BackupFolder);
        Open(BackupFolder);
    }

    void OnOpenLog(object sender, RoutedEventArgs e)
    {
        if (File.Exists(LogFile)) Open(LogFile);
        else StatusText.Text = "No game log yet.";
    }

    void OnChooseGame(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFolderDialog { Title = "Choose your Stardew Valley folder" };
        if (dialog.ShowDialog(this) != true) return;
        if (!File.Exists(Path.Combine(dialog.FolderName, "Stardew Valley.dll")))
        {
            StatusText.Text = "That folder doesn't contain Stardew Valley.";
            return;
        }
        _settings.GamePath = dialog.FolderName;
        _settings.Save();
        UseGame(dialog.FolderName);
    }

#if SELFTEST
    void ScreenshotDelete(string file)
    {
        var window = new DeleteModsWindow(_mods.Where(m => !m.BuiltIn && !m.Mine).ToList())
            { WindowStartupLocation = WindowStartupLocation.Manual, Left = -4000, ShowActivated = false };
        window.Show();
        window.UpdateLayout();
        var root = (FrameworkElement)window.Content;
        int width = (int)root.ActualWidth + 36, height = (int)root.ActualHeight + 36;
        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            dc.DrawRectangle((Brush)FindResource("Panel"), null, new Rect(0, 0, width, height));
            dc.DrawRectangle(new VisualBrush(root) { Stretch = Stretch.None }, null, new Rect(18, 18, root.ActualWidth, root.ActualHeight));
        }
        var bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(visual);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using (var stream = File.Create(file)) encoder.Save(stream);
        window.Close();
        Close();
    }
#endif

    void Screenshot(string file)
    {
        var width = (int)Root.ActualWidth + 40;
        var height = (int)Root.ActualHeight + 40;
        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            dc.DrawRectangle((Brush)FindResource("Panel"), null, new Rect(0, 0, width, height));
            dc.DrawRectangle(new VisualBrush(Root) { Stretch = Stretch.None }, null, new Rect(20, 20, Root.ActualWidth, Root.ActualHeight));
        }
        var bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(visual);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var stream = File.Create(file);
        encoder.Save(stream);
    }
}
