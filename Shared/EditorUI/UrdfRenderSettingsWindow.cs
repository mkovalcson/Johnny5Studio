using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace ServoAnimator;

internal sealed class UrdfRenderSettingsWindow : Window
{
    private readonly ComboBox _renderSelection = new() { Width = 180, HorizontalAlignment = HorizontalAlignment.Left };
    private readonly CheckBox _keepRenderingWhileIdle = new()
    {
        Content = "Keep preview rendering while idle",
        ToolTip = "Keeps the URDF preview render loop active when the scene is still. This increases GPU usage.",
        Margin = new Thickness(12, 0, 0, 0),
        VerticalAlignment = VerticalAlignment.Center
    };
    private readonly CheckBox _smoothCurvedBodySurfaces = new()
    {
        Content = "Smooth curved surfaces",
        ToolTip = "Smooths faceted lighting across the robot. The first use prepares normals for the current model and any tread animation frames.",
        Margin = new Thickness(200, 0, 0, 6)
    };
    private readonly List<(Slider Slider, TextBlock Value, Func<UrdfRenderProfile, double> Read)> _renderSliders = new();
    private bool _syncingRenderer;
    private Slider _antiAliasingSlider;
    private TextBlock _antiAliasingValue, _antiAliasingHint;
    private readonly ComboBox _antiAliasingSelection = new() { Width = 180, HorizontalAlignment = HorizontalAlignment.Left };
    private static string AntiAliasingLabel(UrdfRenderProfile profile) => profile.AntiAliasingMode == UrdfAntiAliasingMode.Fxaa
        ? new[] { "Off", "Low", "Medium", "High", "Ultra" }[profile.FxaaQuality]
        : profile.AntiAliasing == 0 ? "Off" : $"{1 << profile.AntiAliasing}× MSAA";

    private readonly UrdfRenderingSettings _rendering;
    private readonly Action _restored;
    private readonly StackPanel RendererSettingsPanel = new();
    internal string ConfigRoot { get; }
    internal string ModelFile { get; }
    internal UrdfRenderDefaults Preview => UrdfRenderDefaults.Capture(_rendering);

    internal UrdfRenderSettingsWindow(string root, string model, UrdfRenderingSettings rendering,
        Action preview, Action<UrdfRenderDefaults> save)
    {
        ConfigRoot = root;
        ModelFile = model;
        _rendering = rendering.Clone();
        _restored = preview;
        Title = "URDF Render Settings";
        Width = 920;
        Height = 660;
        MinWidth = 690;
        MinHeight = 420;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        SetResourceReference(BackgroundProperty, "AppBackground");
        SetResourceReference(ForegroundProperty, "PrimaryText");
        var dock = new DockPanel { Margin = new Thickness(16) };
        Content = dock;
        var footer = new DockPanel { Margin = new Thickness(0, 12, 0, 0) };
        DockPanel.SetDock(footer, Dock.Bottom);
        dock.Children.Add(footer);
        var actions = new StackPanel { Orientation = Orientation.Horizontal };
        DockPanel.SetDock(actions, Dock.Right);
        footer.Children.Add(actions);
        var saveButton = new Button { Content = "Save Default", MinWidth = 106, Margin = new Thickness(6, 0, 0, 0) };
        var closeButton = new Button { Content = "Close", MinWidth = 76, Margin = new Thickness(6, 0, 0, 0) };
        actions.Children.Add(saveButton);
        actions.Children.Add(closeButton);
        var status = new TextBlock { VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
        status.SetResourceReference(TextBlock.ForegroundProperty, "SecondaryText");
        footer.Children.Add(status);
        string label = ModelLocations.ListRobots(root).FirstOrDefault(choice =>
            string.Equals(choice.File, model, StringComparison.OrdinalIgnoreCase))?.Name
            ?? System.IO.Path.GetFileNameWithoutExtension(model);
        status.Text = "Live preview for " + label;
        saveButton.Click += (_, _) =>
        {
            try
            {
                save(Preview);
                status.Text = "Saved render settings for " + label;
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, ex.Message, Title, MessageBoxButton.OK, MessageBoxImage.Error);
            }
        };
        closeButton.Click += (_, _) => Close();
        dock.Children.Add(new ScrollViewer { Content = RendererSettingsPanel, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        InitializeRenderingControls();
    }

    private void AddHeading(string label)
    {
        var heading = new TextBlock { Text = label, FontSize = 16, FontWeight = FontWeights.SemiBold,
            Margin = new Thickness(0, 14, 0, 6) };
        heading.SetResourceReference(TextBlock.ForegroundProperty, "HeaderText");
        RendererSettingsPanel.Children.Add(heading);
    }

    private void InitializeRenderingControls()
    {
        var title = new TextBlock { Text = "Renderer and quality", FontSize = 16, FontWeight = FontWeights.SemiBold };
        title.SetResourceReference(TextBlock.ForegroundProperty, "HeaderText"); RendererSettingsPanel.Children.Add(title);
        var selection = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 8, 0, 6) };
        selection.Children.Add(new TextBlock { Text = "Renderer", Width = 200, VerticalAlignment = VerticalAlignment.Center });
        _renderSelection.Items.Add("WPF"); _renderSelection.Items.Add("Direct3D 11"); selection.Children.Add(_renderSelection);
        _keepRenderingWhileIdle.SetResourceReference(Control.ForegroundProperty, "PrimaryText");
        selection.Children.Add(_keepRenderingWhileIdle);
        _keepRenderingWhileIdle.Click += (_, _) =>
        {
            if (_syncingRenderer) return;
            _rendering.KeepRenderingWhileIdle = _keepRenderingWhileIdle.IsChecked == true;
            _restored?.Invoke();
        };
        RendererSettingsPanel.Children.Add(selection);
        _smoothCurvedBodySurfaces.SetResourceReference(Control.ForegroundProperty, "PrimaryText");
        RendererSettingsPanel.Children.Add(_smoothCurvedBodySurfaces);
        _smoothCurvedBodySurfaces.Click += (_, _) =>
        {
            if (_syncingRenderer) return;
            _rendering.SmoothCurvedBodySurfaces = _smoothCurvedBodySurfaces.IsChecked == true;
            _restored?.Invoke();
        };
        _renderSelection.SelectionChanged += (_, _) =>
        {
            if (_syncingRenderer) return;
            _rendering.SelectedRenderer = _renderSelection.SelectedIndex == 1 ? UrdfRenderer.Direct3D11 : UrdfRenderer.Wpf;
            SyncRenderingControls(); _restored?.Invoke();
        };
        void Add(string name, string label, double min, double max, string explanation, Func<UrdfRenderProfile, double> read, Action<UrdfRenderProfile, double> write)
        {
            var row = new Grid { Margin = new Thickness(0, 3, 0, 3) };
            foreach (double width in new[] { 200d, 260, 78 }) row.ColumnDefinitions.Add(new() { Width = new GridLength(width) });
            row.ColumnDefinitions.Add(new() { Width = new GridLength(1, GridUnitType.Star) });
            row.Children.Add(new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center });
            var slider = new Slider { Name = name, Minimum = min, Maximum = max, TickFrequency = .05, SmallChange = .05, LargeChange = .25, VerticalAlignment = VerticalAlignment.Center, ToolTip = explanation };
            Grid.SetColumn(slider, 1); row.Children.Add(slider);
            var value = new TextBlock { Margin = new Thickness(8, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            Grid.SetColumn(value, 2); row.Children.Add(value);
            var hint = new TextBlock { Text = explanation, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 0, 0) };
            hint.SetResourceReference(TextBlock.ForegroundProperty, "SecondaryText"); Grid.SetColumn(hint, 3); row.Children.Add(hint);
            RendererSettingsPanel.Children.Add(row); _renderSliders.Add((slider, value, read));
            slider.ValueChanged += (_, _) =>
            {
                if (_syncingRenderer) return;
                write(_rendering.Profile(_rendering.SelectedRenderer), slider.Value);
                value.Text = $"{slider.Value:0.00}×"; _restored?.Invoke();
            };
        }
        var aaSelection = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 6, 0, 3) };
        aaSelection.Children.Add(new TextBlock { Text = "Anti-aliasing type", Width = 200, VerticalAlignment = VerticalAlignment.Center });
        _antiAliasingSelection.Items.Add("MSAA"); _antiAliasingSelection.Items.Add("FXAA");
        aaSelection.Children.Add(_antiAliasingSelection); RendererSettingsPanel.Children.Add(aaSelection);
        _antiAliasingSelection.SelectionChanged += (_, _) =>
        {
            if (_syncingRenderer || _rendering.SelectedRenderer != UrdfRenderer.Direct3D11) return;
            _rendering.Direct3D11.AntiAliasingMode = _antiAliasingSelection.SelectedIndex == 1 ? UrdfAntiAliasingMode.Fxaa : UrdfAntiAliasingMode.Msaa;
            SyncRenderingControls(); _restored?.Invoke();
        };
        var aaRow = new Grid { Margin = new Thickness(0, 3, 0, 3) };
        foreach (double width in new[] { 200d, 260, 78 }) aaRow.ColumnDefinitions.Add(new() { Width = new GridLength(width) });
        aaRow.ColumnDefinitions.Add(new() { Width = new GridLength(1, GridUnitType.Star) });
        aaRow.Children.Add(new TextBlock { Text = "Anti-aliasing / edge smoothing", VerticalAlignment = VerticalAlignment.Center });
        _antiAliasingSlider = new Slider { Name = "RenderAntiAliasing", Minimum = 0, Maximum = 3, TickFrequency = 1,
            SmallChange = 1, LargeChange = 1, IsSnapToTickEnabled = true, TickPlacement = System.Windows.Controls.Primitives.TickPlacement.BottomRight,
            VerticalAlignment = VerticalAlignment.Center, ToolTip = "Off → 2× → 4× → 8×. Higher quality smooths edges and increases GPU work." };
        Grid.SetColumn(_antiAliasingSlider, 1); aaRow.Children.Add(_antiAliasingSlider);
        _antiAliasingValue = new TextBlock { Margin = new Thickness(8, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        Grid.SetColumn(_antiAliasingValue, 2); aaRow.Children.Add(_antiAliasingValue);
        _antiAliasingHint = new TextBlock { TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 0, 0) };
        _antiAliasingHint.SetResourceReference(TextBlock.ForegroundProperty, "SecondaryText");
        Grid.SetColumn(_antiAliasingHint, 3); aaRow.Children.Add(_antiAliasingHint); RendererSettingsPanel.Children.Add(aaRow);
        _antiAliasingSlider.ValueChanged += (_, _) =>
        {
            if (_syncingRenderer || _rendering.SelectedRenderer != UrdfRenderer.Direct3D11) return;
            int quality = (int)Math.Round(_antiAliasingSlider.Value);
            var profile = _rendering.Direct3D11;
            if (profile.AntiAliasingMode == UrdfAntiAliasingMode.Fxaa) profile.FxaaQuality = quality;
            else profile.AntiAliasing = quality;
            _antiAliasingValue.Text = AntiAliasingLabel(profile); _restored?.Invoke();
        };
        var reset = new Button { Content = "Reset selected renderer", HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 6, 0, 0), Padding = new Thickness(8, 3, 8, 3) };
        reset.Click += (_, _) =>
        {
            if (_rendering.SelectedRenderer == UrdfRenderer.Direct3D11) _rendering.Direct3D11 = new(); else _rendering.Wpf = new();
            SyncRenderingControls(); _restored?.Invoke();
        };
        RendererSettingsPanel.Children.Add(reset);
        AddHeading("Lighting");
        Add("RenderBrightness", "Brightness", 0, 3, "Overall brightness of the 3D surface.", p => p.Brightness, (p, v) => p.Brightness = v);
        Add("RenderAmbient", "Shadow fill / ambient light", 0, 4, "Raise ambient light to brighten shadowed surfaces.", p => p.AmbientLight, (p, v) => p.AmbientLight = v);
        Add("RenderKey", "Key / directional lighting", 0, 3, "Strength of the studio directional and point lights.", p => p.KeyLight, (p, v) => p.KeyLight = v);
        Add("RenderHighlights", "Highlights", 0, 2, "Bright-area strength; lower it to soften intense highlights.", p => p.Highlights, (p, v) => p.Highlights = v);
        AddHeading("Tone");
        Add("RenderGamma", "Gamma / midtones", .25, 3, "Above 1 brightens midtones; below 1 darkens them.", p => p.Gamma, (p, v) => p.Gamma = v);
        Add("RenderContrast", "Contrast", 0, 2, "Below 1 softens contrast; above 1 increases it.", p => p.Contrast, (p, v) => p.Contrast = v);
        Add("RenderLensReflectivity", "Lens reflectivity", 0, 2, "0 = Off • 1 = current appearance • 2 = stronger reflections. Keeps the lens shape and iris opening unchanged.", p => p.LensReflectivity, (p, v) => p.LensReflectivity = v);
        SyncRenderingControls();
    }
    private void SyncRenderingControls()
    {
        _rendering.Normalize(); _syncingRenderer = true;
        try
        {
            _renderSelection.SelectedIndex = _rendering.SelectedRenderer == UrdfRenderer.Direct3D11 ? 1 : 0;
            _keepRenderingWhileIdle.IsChecked = _rendering.KeepRenderingWhileIdle;
            _smoothCurvedBodySurfaces.IsChecked = _rendering.SmoothCurvedBodySurfaces;
            var profile = _rendering.Profile(_rendering.SelectedRenderer);
            foreach (var control in _renderSliders) { control.Slider.Value = control.Read(profile); control.Value.Text = $"{control.Slider.Value:0.00}×"; }
            bool dx11 = _rendering.SelectedRenderer == UrdfRenderer.Direct3D11;
            bool fxaa = profile.AntiAliasingMode == UrdfAntiAliasingMode.Fxaa;
            _antiAliasingSelection.IsEnabled = dx11;
            _antiAliasingSelection.SelectedIndex = fxaa ? 1 : 0;
            _antiAliasingSlider.IsEnabled = dx11;
            _antiAliasingSlider.Maximum = fxaa ? 4 : 3;
            _antiAliasingSlider.Value = fxaa ? profile.FxaaQuality : profile.AntiAliasing;
            _antiAliasingSlider.ToolTip = fxaa ? "Off → Low → Medium → High → Ultra. Smooths the finished 3D image; may soften fine detail."
                : "Off → 2× → 4× → 8×. Smooths geometry edges; higher sample counts use more GPU time.";
            _antiAliasingValue.Text = dx11 ? AntiAliasingLabel(profile) : "Auto";
            _antiAliasingHint.Text = dx11 ? fxaa ? "Smooths the finished 3D image; can soften detail. MSAA is disabled. Default FXAA quality: High."
                : "Smooths geometry edges; limited to hardware support. Default: 4×. FXAA is disabled."
                : "WPF manages edge smoothing automatically. Select Direct3D 11 to adjust the sample count.";
        }
        finally { _syncingRenderer = false; }
    }
}
