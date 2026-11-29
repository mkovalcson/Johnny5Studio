using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace ServoAnimator;

public partial class UrdfConfigWindow
{
    private readonly ComboBox _weatheringSelection = new() { Name = "RenderWeathering", Width = 220, HorizontalAlignment = HorizontalAlignment.Left };
    private readonly ComboBox _finishSelection = new() { Name = "RobotFinish", Width = 220 };
    private readonly ComboBox _accessorySelection = new() { Name = "DefaultAccessory", Width = 220 };
    private readonly TextBlock _weatheringProgress = new() { Name = "WeatheringProgress", TextWrapping = TextWrapping.Wrap, Margin = new Thickness(200,0,0,6), Visibility = Visibility.Collapsed };
    private bool _syncingRenderer;

    private void InitializeRenderingControls()
    {
        void Choice(string label, ComboBox combo, string[] options, string hint)
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0,3,0,6) };
            var labelText = new TextBlock { Text = label, Width = 200, VerticalAlignment = VerticalAlignment.Center };
            labelText.SetResourceReference(TextBlock.ForegroundProperty, "PrimaryText");
            row.Children.Add(labelText);
            foreach (var option in options) combo.Items.Add(option);
            row.Children.Add(combo);
            var helpText = new TextBlock { Text = hint, Margin = new Thickness(12,0,0,0), VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap, MaxWidth = 390 };
            helpText.SetResourceReference(TextBlock.ForegroundProperty, "SecondaryText");
            row.Children.Add(helpText);
            RendererSettingsPanel.Children.Add(row);
        }
        Choice("Robot finish", _finishSelection, new[] { "Original colors", "Gold Johnny" }, "Gold body, eye tubes and supports; optics, LEDs, bellows, piston shafts and black treads retain their colors.");
        Choice("Default accessory", _accessorySelection, new[] { "None", "Toolbox", "Laser" }, "Used until a timeline command selects or hides an accessory.");
        _finishSelection.SelectionChanged += (_,_) => { if (_syncingRenderer) return; _config.Rendering.RobotFinish = (UrdfRobotFinish)Math.Max(0,_finishSelection.SelectedIndex); SyncRenderingControls(); _restored?.Invoke(); };
        _accessorySelection.SelectionChanged += (_,_) => { if (_syncingRenderer) return; _config.Rendering.DefaultAccessory = (UrdfAccessory)Math.Max(0,_accessorySelection.SelectedIndex); _restored?.Invoke(); };
        var weathering = new Grid { Margin = new Thickness(0, 3, 0, 6) };
        weathering.ColumnDefinitions.Add(new() { Width = new GridLength(200) });
        weathering.ColumnDefinitions.Add(new() { Width = new GridLength(220) });
        weathering.ColumnDefinitions.Add(new() { Width = new GridLength(1, GridUnitType.Star) });
        var weatheringLabel = new TextBlock { Text = "Weathering / distress", VerticalAlignment = VerticalAlignment.Center };
        weatheringLabel.SetResourceReference(TextBlock.ForegroundProperty, "PrimaryText");
        weathering.Children.Add(weatheringLabel);
        foreach (string option in new[] { "0 — Clean", "1 — Light wear", "2 — Workshop used", "3 — Outdoor aged" }) _weatheringSelection.Items.Add(option);
        Grid.SetColumn(_weatheringSelection, 1); weathering.Children.Add(_weatheringSelection);
        var weatheringHint = new TextBlock { Text = "Shared by both renderers. Previews immediately; Save Default keeps the selection.", TextWrapping = TextWrapping.Wrap, Margin = new Thickness(12,0,0,0), VerticalAlignment = VerticalAlignment.Center };
        weatheringHint.SetResourceReference(TextBlock.ForegroundProperty, "SecondaryText");
        Grid.SetColumn(weatheringHint, 2); weathering.Children.Add(weatheringHint);
        RendererSettingsPanel.Children.Add(weathering);
        _weatheringProgress.SetResourceReference(TextBlock.ForegroundProperty,"SecondaryText");
        RendererSettingsPanel.Children.Add(_weatheringProgress);
        var preparationTimer=new System.Windows.Threading.DispatcherTimer { Interval=TimeSpan.FromMilliseconds(100) };
        preparationTimer.Tick+=(_,_) =>
        {
            var message=UrdfScene.WeatheringActivity;
            _weatheringProgress.Text=message;
            _weatheringProgress.Visibility=string.IsNullOrEmpty(message)?Visibility.Collapsed:Visibility.Visible;
        };
        preparationTimer.Start(); Closed+=(_,_)=>preparationTimer.Stop();
        _weatheringSelection.SelectionChanged += (_, _) =>
        {
            if (_syncingRenderer || _config == null || _weatheringSelection.SelectedIndex < 0) return;
            _config.Rendering.WeatheringLevel = _weatheringSelection.SelectedIndex; _restored?.Invoke();
        };
        SyncRenderingControls();
    }

    private void SyncRenderingControls()
    {
        _config.Rendering.Normalize();
        _syncingRenderer = true;
        try
        {
            _weatheringSelection.SelectedIndex = _config.Rendering.WeatheringLevel;
            _finishSelection.SelectedIndex = (int)_config.Rendering.RobotFinish;
            bool supportsAccessory = RobotModelGeometry.SupportsAccessory(_modelFile ?? UrdfModelSettings.Load(_configRoot).SelectedFile);
            _accessorySelection.IsEnabled = supportsAccessory;
            _accessorySelection.SelectedIndex = supportsAccessory ? (int)_config.Rendering.DefaultAccessory : 0;
            _accessorySelection.ToolTip = supportsAccessory
                ? "Used until a timeline command selects or hides an accessory."
                : "This model has no selectable shoulder accessory.";
            _weatheringSelection.IsEnabled = _config.Rendering.RobotFinish == UrdfRobotFinish.Original;
            _weatheringSelection.ToolTip = _weatheringSelection.IsEnabled ? "Wear applied to original materials." : "Gold Johnny uses a polished gold finish. Your weathering selection is retained for Original colors.";
        }
        finally { _syncingRenderer = false; }
    }
}
