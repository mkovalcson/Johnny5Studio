using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace ServoAnimator;

internal sealed partial class BackdropEditorWindow
{
    private readonly Dictionary<string, Slider> backgroundSliders = new();
    private readonly Dictionary<string, FrameworkElement> backgroundSections = new();
    private ComboBox backgroundType;
    private RobotHeadView backgroundPreview;
    private BackdropCommand previewBaseline;
    private TextBlock backgroundStatus;
    private DispatcherTimer backgroundDebounce;
    private bool backgroundBuilding;

    private void BuildBackgroundOnly(string root, RobotHeadView source)
    {
        // Change Background is an environment cue. Camera, placement and props have their own commands.
        Result.Apply = new SceneApplyOptions();
        Title = "Change Background"; Width = 1180; Height = 820; MinWidth = 930; MinHeight = 620;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        SetResourceReference(BackgroundProperty, "AppBackground"); SetResourceReference(ForegroundProperty, "PrimaryText");
        backgroundBuilding = true;
        var dock = new DockPanel { Margin = new(12) }; Content = dock;
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        DockPanel.SetDock(buttons, Dock.Bottom); dock.Children.Add(buttons);
        void Button(Panel parent, string title, Action action)
        {
            var button = new Button { Content = title, Margin = new(4), Padding = new(12, 6, 12, 6) }; parent.Children.Add(button);
            button.Click += (_, _) => { try { action(); } catch (Exception ex) { backgroundStatus.Text = ex.Message; } };
        }
        Button(buttons, "Cancel", () => DialogResult = false);
        Button(buttons, "Apply to timeline", () => { CommitBackground(root); DialogResult = true; });
        backgroundStatus = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new(4), Foreground = Brushes.Gold };
        DockPanel.SetDock(backgroundStatus, Dock.Bottom); dock.Children.Add(backgroundStatus);
        var grid = new Grid(); grid.ColumnDefinitions.Add(new() { Width = new(390) }); grid.ColumnDefinitions.Add(new() { Width = new(8) }); grid.ColumnDefinitions.Add(new()); dock.Children.Add(grid);
        var form = new StackPanel { Margin = new(0, 0, 12, 0) };
        grid.Children.Add(new ScrollViewer { Content = form, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        var splitter = new GridSplitter { Width = 5, HorizontalAlignment = HorizontalAlignment.Stretch }; Grid.SetColumn(splitter, 1); grid.Children.Add(splitter);
        var visual = new DockPanel(); Grid.SetColumn(visual, 2); grid.Children.Add(visual);
        var heading = new TextBlock { Text = "Background preview", FontWeight = FontWeights.SemiBold, Margin = new(6) }; DockPanel.SetDock(heading, Dock.Top); visual.Children.Add(heading);
        var hint = new TextBlock { Text = "Preview only · Drag to orbit · Wheel to zoom\nCamera, robot position and props are preserved when you apply.", TextWrapping = TextWrapping.Wrap, Margin = new(6) };
        DockPanel.SetDock(hint, Dock.Bottom); visual.Children.Add(hint);
        backgroundPreview = new RobotHeadView(true); visual.Children.Add(backgroundPreview);
        backgroundPreview.PresentationRootOverride = root;
        if (source?.CurrentModelScene != null)
        {
            backgroundPreview.PrepareRendererComparison(source);
            foreach (var control in BodyControlCatalog.Controls.Where(c => !BodyControlCatalog.IsGang(c.Servo) && !BodyControlCatalog.IsLegacyShoulder(c.Servo)))
                backgroundPreview.ApplyBodyControl(control.Servo, source.BodyPosition(control.Servo));
        }
        backgroundPreview.IsHitTestVisible = true; backgroundPreview.PresentationRootOverride = root;
        previewBaseline = new BackdropCommand { Background = source?.CaptureBackground() ?? Result.Background.Clone(), Framing = source?.CaptureCurrentFraming() };
        if (source?.CaptureStage() is UrdfStageSettings liveStage) previewBaseline.Background.Stage = liveStage;
        void Label(Panel parent, string text) => parent.Children.Add(new TextBlock { Text = text, FontWeight = FontWeights.SemiBold, Margin = new(0, 14, 0, 5), TextWrapping = TextWrapping.Wrap });
        void Field(Panel parent, string text, UIElement field) { Label(parent, text); parent.Children.Add(field); }
        StackPanel Section(string key) { var panel = new StackPanel(); backgroundSections[key] = panel; form.Children.Add(panel); return panel; }
        Label(form, "Environment");
        form.Children.Add(new TextBlock { Text = "Change the backdrop without changing robot motion, camera controls or props.", TextWrapping = TextWrapping.Wrap });
        backgroundType = new ComboBox();
        string[] names = ["Studio", "Solid color", "2D image", "Moving 2D image", "3D URDF backdrop"];
        foreach (var mode in Enum.GetValues<UrdfBackgroundMode>()) backgroundType.Items.Add(new ComboBoxItem { Content = names[(int)mode], Tag = mode });
        backgroundType.SelectedIndex = (int)Result.Background.BackgroundMode; Field(form, "Background type", backgroundType);
        var colorSection = Section("color"); var color = new TextBox { Text = Result.Background.BackgroundColor };
        Field(colorSection, "Color (#RRGGBB)", color);
        _commit.Add(() => { if (Result.Background.BackgroundMode == UrdfBackgroundMode.Color) _ = ColorConverter.ConvertFromString(color.Text); Result.Background.BackgroundColor = color.Text; });
        var swatches = new WrapPanel(); colorSection.Children.Add(swatches);
        foreach (var swatch in new[] { ("White", "#FFFFFF"), ("Black", "#000000"), ("Green", "#00FF00"), ("Blue", "#102840") })
            Button(swatches, swatch.Item1, () => color.Text = swatch.Item2);
        var imageSection = Section("image"); var image = new TextBox { Text = ConfigPathService.Reference(root, Result.Background.BackgroundImage), TextWrapping = TextWrapping.Wrap };
        Field(imageSection, "Background image", image);
        _commit.Add(() => Result.Background.BackgroundImage = image.Text);
        Button(imageSection, "Choose / import image…", () =>
        {
            var picker = new Microsoft.Win32.OpenFileDialog { InitialDirectory = Directory.Exists(Path.Combine(root, UrdfPresentationSettings.ImageFolder)) ? Path.Combine(root, UrdfPresentationSettings.ImageFolder) : root, Filter = "Images|*.png;*.jpg;*.jpeg;*.bmp;*.gif;*.tif;*.tiff" };
            if (picker.ShowDialog(this) == true) image.Text = UrdfPresentationSettings.ImportImage(root, picker.FileName);
        });
        imageSection.Children.Add(new TextBlock { Text = "Static images show the whole picture. Moving images fill the view while panning and zooming.", TextWrapping = TextWrapping.Wrap, Margin = new(0, 6, 0, 0) });
        var motion = Section("motion"); Label(motion, "Image motion");
        Number(motion, "Motion speed", "speed", Result.Background.BackgroundMotionSpeed, .1, 5, .05, v => Result.Background.BackgroundMotionSpeed = v);
        Number(motion, "Frame rate (fps)", "fps", Result.Background.BackgroundFrameRate, 1, 60, 1, v => Result.Background.BackgroundFrameRate = (int)v, true);
        Number(motion, "Minimum zoom (%)", "minZoom", Result.Background.BackgroundZoomMinimum, 100, 400, 1, v => Result.Background.BackgroundZoomMinimum = v);
        Number(motion, "Maximum zoom (%)", "maxZoom", Result.Background.BackgroundZoomMaximum, 100, 400, 1, v => Result.Background.BackgroundZoomMaximum = v);
        Number(motion, "Pan amount (%)", "pan", Result.Background.BackgroundPanAmount, 0, 100, 1, v => Result.Background.BackgroundPanAmount = v);
        Number(motion, "Time between targets (seconds)", "target", Result.Background.BackgroundTargetSeconds, .5, 120, .5, v => Result.Background.BackgroundTargetSeconds = v);
        Number(motion, "Random seed", "seed", Result.Background.BackgroundSeed, 0, 1000, 1, v => Result.Background.BackgroundSeed = (int)v, true);
        void Check(Panel parent, string text, bool value, Action<bool> assign)
        {
            var check = new CheckBox { Content = text, IsChecked = value, Margin = new(0, 7, 0, 3) }; parent.Children.Add(check);
            _commit.Add(() => assign(check.IsChecked == true)); check.Checked += (_, _) => QueueBackgroundPreview(); check.Unchecked += (_, _) => QueueBackgroundPreview();
        }
        Check(motion, "Allow image rotation", Result.Background.BackgroundRotation, v => Result.Background.BackgroundRotation = v);
        Check(motion, "Allow half turns", Result.Background.BackgroundHalfTurns, v => Result.Background.BackgroundHalfTurns = v);
        var stage = Section("stage");
        var model = new TextBox { Text = ConfigPathService.Reference(root, Result.Background.Stage.ModelFile), TextWrapping = TextWrapping.Wrap };
        Field(stage, "3D backdrop", model); _commit.Add(() => Result.Background.Stage.ModelFile = model.Text);
        Button(stage, "Choose 3D backdrop…", () => { var chosen = UrdfBackdropBrowser.Choose(this, root); if (chosen != null) model.Text = ConfigPathService.Reference(root, chosen); });
        Check(stage, "Detect floor from backdrop", Result.Background.Stage.DetectFloor, v => { Result.Background.Stage.DetectFloor = v; ((FrameworkElement)backgroundSliders["floor"].Parent).IsEnabled = !v; });
        Number(stage, "Floor height (m)", "floor", Result.Background.Stage.FloorHeight, -10, 10, .01, v => Result.Background.Stage.FloorHeight = v);
        ((FrameworkElement)backgroundSliders["floor"].Parent).IsEnabled = !Result.Background.Stage.DetectFloor;
        foreach (var box in new[] { color, image, model }) box.TextChanged += (_, _) => QueueBackgroundPreview();
        backgroundType.SelectionChanged += (_, _) => { UpdateBackgroundSections(); QueueBackgroundPreview(); };
        backgroundDebounce = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(180) };
        backgroundDebounce.Tick += (_, _) => { backgroundDebounce.Stop(); UpdateBackgroundPreview(root); };
        backgroundBuilding = false; UpdateBackgroundSections();
        Loaded += (_, _) => UpdateBackgroundPreview(root);
        Closed += (_, _) => { backgroundDebounce.Stop(); backgroundPreview.CancelStartupPreview(); backgroundPreview.ResetTimelineProps(); backgroundPreview.SelectRenderer(UrdfRenderer.Wpf); };
        HelpSystem.EnableContextHelp(this, "urdf-backdrops");
    }

    private void Number(Panel panel, string label, string key, double value, double min, double max, double step, Action<double> assign, bool integer = false)
    {
        var grid = new Grid { Margin = new(0, 5, 0, 7) }; grid.ColumnDefinitions.Add(new()); grid.ColumnDefinitions.Add(new() { Width = new(83) });
        grid.RowDefinitions.Add(new() { Height = GridLength.Auto }); grid.RowDefinitions.Add(new() { Height = GridLength.Auto });
        var title = new TextBlock { Text = label }; Grid.SetColumnSpan(title, 2); grid.Children.Add(title);
        var slider = new Slider { Minimum = Math.Min(min, value), Maximum = Math.Max(max, value), Value = value, SmallChange = step, LargeChange = step * 10, TickFrequency = step, IsSnapToTickEnabled = integer, Margin = new(0, 5, 8, 0) };
        var box = new TextBox { Text = value.ToString("0.####", CultureInfo.CurrentCulture), Margin = new(0, 3, 0, 0) };
        System.Windows.Automation.AutomationProperties.SetName(slider, label); System.Windows.Automation.AutomationProperties.SetName(box, label + " exact value");
        Grid.SetRow(slider, 1); grid.Children.Add(slider); Grid.SetRow(box, 1); Grid.SetColumn(box, 1); grid.Children.Add(box); panel.Children.Add(grid); backgroundSliders[key] = slider;
        bool updating = false;
        slider.ValueChanged += (_, _) => { if (updating) return; updating = true; box.Text = slider.Value.ToString("0.####", CultureInfo.CurrentCulture); updating = false; QueueBackgroundPreview(); };
        box.TextChanged += (_, _) => { if (updating) return; if (double.TryParse(box.Text, NumberStyles.Float, CultureInfo.CurrentCulture, out var number) && double.IsFinite(number)) { updating = true; slider.Value = Math.Clamp(number, slider.Minimum, slider.Maximum); updating = false; } QueueBackgroundPreview(); };
        _commit.Add(() => { if (!double.TryParse(box.Text, NumberStyles.Float, CultureInfo.CurrentCulture, out var number) || !double.IsFinite(number) || number < slider.Minimum || number > slider.Maximum || (integer && number != Math.Truncate(number))) throw new InvalidDataException(label + " must be " + min + "–" + max + (integer ? " (whole numbers)." : ".")); assign(number); });
    }
    private void UpdateBackgroundSections()
    {
        var mode = (UrdfBackgroundMode)((ComboBoxItem)backgroundType.SelectedItem).Tag;
        Result.Background.BackgroundMode = mode;
        backgroundSections["color"].Visibility = mode == UrdfBackgroundMode.Color ? Visibility.Visible : Visibility.Collapsed;
        backgroundSections["image"].Visibility = mode is UrdfBackgroundMode.Image or UrdfBackgroundMode.MovingImage ? Visibility.Visible : Visibility.Collapsed;
        backgroundSections["motion"].Visibility = mode == UrdfBackgroundMode.MovingImage ? Visibility.Visible : Visibility.Collapsed;
        backgroundSections["stage"].Visibility = mode == UrdfBackgroundMode.Urdf3D ? Visibility.Visible : Visibility.Collapsed;
    }
    private void QueueBackgroundPreview() { if (backgroundBuilding || backgroundDebounce == null) return; backgroundDebounce.Stop(); backgroundDebounce.Start(); }
    private void CommitBackground(string root)
    {
        foreach (var action in _commit) action();
        if (Result.Background.BackgroundMode == UrdfBackgroundMode.MovingImage && Result.Background.BackgroundZoomMaximum < Result.Background.BackgroundZoomMinimum) throw new InvalidDataException("Maximum zoom must be at least the minimum zoom.");
        Result.Apply = new SceneApplyOptions(); Result.Framing = null;
        Result.Background.Stage.RobotFraming = null;
        Result.Background.EnsureLocalImage(root); Result.Validate(root);
    }
    private void UpdateBackgroundPreview(string root)
    {
        try
        {
            CommitBackground(root);
            var merged = SceneSettings.Merge(previewBaseline, Result, new SceneApplyOptions());
            var frame = backgroundPreview.CaptureCurrentFraming();
            backgroundPreview.SetTimelineBackground(merged.Background); backgroundPreview.ApplyFraming(frame);
            backgroundStatus.Text = "Preview updated. Apply changes only the background.";
        }
        catch (Exception ex) { backgroundStatus.Text = ex.Message; }
    }
    internal void CheckBackgroundEditor(Action<bool, string> check, string root)
    {
        check(!backgroundSliders.ContainsKey("robotX") && !backgroundSliders.ContainsKey("cameraZoom") && backgroundSections.Keys.Order().SequenceEqual(new[] { "color", "image", "motion", "stage" }), "Change Background exposes environment sections without robot or camera controls.");
        backgroundType.SelectedIndex = (int)UrdfBackgroundMode.MovingImage;
        check(backgroundSections["motion"].Visibility == Visibility.Visible && backgroundSections["stage"].Visibility == Visibility.Collapsed, "Background type switches show only relevant editing controls.");
        backgroundSliders["speed"].Value = 2.5;
        // Validate the controls using the studio mode; no image asset is needed for this check.
        backgroundType.SelectedIndex = (int)UrdfBackgroundMode.Studio; CommitBackground(root);
        check(Result.Background.BackgroundMotionSpeed == 2.5, "Background sliders commit the exact edited values.");
        check(Result.Apply.Background && !Result.Apply.Camera && !Result.Apply.Placement && !Result.Apply.Props && Result.Framing == null, "Applying Change Background cannot reset camera, robot placement or props.");
        backgroundType.SelectedIndex = (int)UrdfBackgroundMode.Color; UpdateBackgroundPreview(root);
        check(backgroundPreview.CaptureBackground().BackgroundMode == UrdfBackgroundMode.Color, "The background editor updates an independent rendered preview before applying.");
    }
    internal void CaptureBackgroundEditor(string file)
    {
        backgroundType.SelectedIndex = (int)UrdfBackgroundMode.MovingImage;
        var visual = (FrameworkElement)Content;
        visual.Measure(new Size(Width - 20, Height - 40)); visual.Arrange(new Rect(0, 0, Width - 20, Height - 40)); visual.UpdateLayout();
        backgroundPreview.SelectRenderer(UrdfRenderer.Wpf);
        var bitmap = new System.Windows.Media.Imaging.RenderTargetBitmap((int)visual.ActualWidth, (int)visual.ActualHeight, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(visual); var encoder = new System.Windows.Media.Imaging.PngBitmapEncoder(); encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bitmap));
        using var stream = File.Create(file); encoder.Save(stream);
    }
}
