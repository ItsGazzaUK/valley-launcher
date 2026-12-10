using System.Windows;
using System.Windows.Controls;

namespace ValleyLauncher;

/// <summary>Pick which of the other people's mods to delete. Everything starts ticked; untick to keep.</summary>
public class DeleteModsWindow : Window
{
    readonly List<(CheckBox Box, ModFolder Mod)> _rows = new();
    readonly Button _delete = new() { Margin = new Thickness(8, 0, 0, 0) };

    public List<ModFolder> Chosen => _rows.Where(r => r.Box.IsChecked == true).Select(r => r.Mod).ToList();

    public DeleteModsWindow(List<ModFolder> mods)
    {
        Title = "Delete mods";
        Width = 560;
        Height = 640;
        MinWidth = 420;
        MinHeight = 380;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ShowInTaskbar = false;
        SetResourceReference(BackgroundProperty, "Panel");

        var root = new DockPanel { Margin = new Thickness(18) };

        var intro = new TextBlock
        {
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 0, 0, 12),
            Text = "Every mod except your Valley Finder and SMAPI's own two helpers. Untick any you want to keep.\n"
                   + "Deleted mods go to the Windows Recycle Bin, so you can get them back."
        };
        DockPanel.SetDock(intro, Dock.Top);
        root.Children.Add(intro);

        var buttons = new DockPanel { Margin = new Thickness(0, 12, 0, 0) };
        var all = new Button { Content = "Untick all", Margin = new Thickness(0) };
        all.Click += (_, _) =>
        {
            bool tick = Chosen.Count == 0;
            foreach (var row in _rows) row.Box.IsChecked = tick;
        };
        var cancel = new Button { Content = "Cancel", IsCancel = true, Margin = new Thickness(8, 0, 0, 0) };
        _delete.Style = (Style)Application.Current.FindResource("Primary");
        _delete.Margin = new Thickness(8, 0, 0, 0);
        _delete.Click += (_, _) => DialogResult = true;
        DockPanel.SetDock(all, Dock.Left);
        DockPanel.SetDock(_delete, Dock.Right);
        DockPanel.SetDock(cancel, Dock.Right);
        buttons.Children.Add(all);
        buttons.Children.Add(_delete);
        buttons.Children.Add(cancel);
        buttons.LastChildFill = false;
        DockPanel.SetDock(buttons, Dock.Bottom);
        root.Children.Add(buttons);

        var list = new StackPanel();
        foreach (var mod in mods.OrderBy(m => m.Name, StringComparer.OrdinalIgnoreCase))
        {
            var author = mod.Mods.FirstOrDefault()?.Author;
            // a TextBlock, so an underscore in a mod's name isn't swallowed as a keyboard shortcut
            var box = new CheckBox
            {
                IsChecked = true,
                Margin = new Thickness(0, 0, 0, 8),
                Content = new TextBlock { Text = mod.Name + (string.IsNullOrWhiteSpace(author) ? "" : $"   by {author}"), TextTrimming = TextTrimming.CharacterEllipsis }
            };
            box.Checked += (_, _) => Count(all);
            box.Unchecked += (_, _) => Count(all);
            _rows.Add((box, mod));
            list.Children.Add(box);
        }
        root.Children.Add(new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = list });

        Content = root;
        Count(all);
    }

    void Count(Button all)
    {
        int n = Chosen.Count;
        _delete.Content = n == 1 ? "Delete 1 mod" : $"Delete {n} mods";
        _delete.IsEnabled = n > 0;
        all.Content = n == 0 ? "Tick all" : "Untick all";
    }
}
