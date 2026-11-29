using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace ServoAnimator;

internal sealed class UrdfBackdropBrowser : Window
{
    private sealed record Entry(string Label, string Path, bool IsFolder);

    private readonly TextBox _location = new() { MinWidth = 220, Margin = new Thickness(0, 0, 6, 0) };
    private readonly ListBox _entries = new() { DisplayMemberPath = nameof(Entry.Label) };
    private readonly TextBlock _status = new() { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 8) };
    private readonly Button _up = new() { Content = "Up", MinWidth = 54, Margin = new Thickness(0, 0, 6, 0) };
    private string _directory;
    private string SelectedFile { get; set; }

    internal static string Choose(Window owner, string configRoot)
    {
        string scenery = ModelLocations.Folder(configRoot, scenery: true);
        string legacy = Path.Combine(configRoot, "UrdfBackgrounds");
        string start = Directory.Exists(scenery) ? scenery : Directory.Exists(legacy) ? legacy : configRoot;
        var browser = new UrdfBackdropBrowser(owner, start);
        return browser.ShowDialog() == true ? browser.SelectedFile : null;
    }

    internal UrdfBackdropBrowser(Window owner, string start)
    {
        if (owner != null) Owner = owner;
        Title = "Browse for a URDF backdrop";
        Width = 620;
        Height = 460;
        MinWidth = 420;
        MinHeight = 320;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;

        var dock = new DockPanel { Margin = new Thickness(14) };
        Content = dock;
        var navigation = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
        DockPanel.SetDock(navigation, Dock.Top);
        dock.Children.Add(navigation);
        DockPanel.SetDock(_up, Dock.Left);
        navigation.Children.Add(_up);
        var go = new Button { Content = "Go", MinWidth = 54 };
        DockPanel.SetDock(go, Dock.Right);
        navigation.Children.Add(go);
        System.Windows.Automation.AutomationProperties.SetName(_location, "Folder or URDF file path");
        navigation.Children.Add(_location);

        var footer = new StackPanel();
        DockPanel.SetDock(footer, Dock.Bottom);
        dock.Children.Add(footer);
        footer.Children.Add(_status);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        footer.Children.Add(buttons);
        var open = new Button { Content = "Open", MinWidth = 84, Margin = new Thickness(0, 0, 8, 0), IsEnabled = false };
        buttons.Children.Add(open);
        buttons.Children.Add(new Button { Content = "Cancel", IsCancel = true, MinWidth = 84 });
        System.Windows.Automation.AutomationProperties.SetName(_entries, "Folders and URDF files");
        dock.Children.Add(_entries);

        _up.Click += (_, _) => Navigate(Directory.GetParent(_directory)?.FullName);
        go.Click += (_, _) => Go();
        _location.KeyDown += (_, e) => { if (e.Key == Key.Enter) { e.Handled = true; Go(); } };
        _entries.SelectionChanged += (_, _) => open.IsEnabled = _entries.SelectedItem is Entry;
        open.Click += (_, _) => OpenSelected();
        _entries.MouseDoubleClick += (_, e) =>
        {
            if (e.OriginalSource is DependencyObject source && ItemsControl.ContainerFromElement(_entries, source) is ListBoxItem)
                OpenSelected();
        };
        _entries.KeyDown += (_, e) => { if (e.Key == Key.Enter) { e.Handled = true; OpenSelected(); } };
        Navigate(start);
    }

    private void Go()
    {
        string input = _location.Text.Trim().Trim('"');
        if (File.Exists(input)) SelectFile(input);
        else Navigate(input);
    }

    private void Navigate(string folder)
    {
        try
        {
            string path = Path.GetFullPath(folder);
            var entries = Directory.EnumerateDirectories(path)
                .OrderBy(x => x, StringComparer.OrdinalIgnoreCase)
                .Select(x => new Entry(Path.GetFileName(x) + "\\", x, true))
                .Concat(Directory.EnumerateFiles(path)
                    .Where(x => string.Equals(Path.GetExtension(x), ".urdf", StringComparison.OrdinalIgnoreCase))
                    .OrderBy(x => x, StringComparer.OrdinalIgnoreCase)
                    .Select(x => new Entry(Path.GetFileName(x), x, false)))
                .ToArray();
            _directory = path;
            _location.Text = path;
            _up.IsEnabled = Directory.GetParent(path) != null;
            _entries.ItemsSource = entries;
            _status.Text = entries.Length == 0 ? "This folder has no URDF files or subfolders." : "";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            _up.IsEnabled = _directory != null && Directory.GetParent(_directory) != null;
            _status.Text = $"Could not open this folder. {ex.Message}";
        }
    }

    private void OpenSelected()
    {
        if (_entries.SelectedItem is not Entry entry) return;
        if (entry.IsFolder) Navigate(entry.Path);
        else SelectFile(entry.Path);
    }

    private void SelectFile(string file)
    {
        if (!string.Equals(Path.GetExtension(file), ".urdf", StringComparison.OrdinalIgnoreCase) || !File.Exists(file))
        {
            _status.Text = "Choose an existing .urdf file.";
            return;
        }
        SelectedFile = Path.GetFullPath(file);
        DialogResult = true;
    }
}

