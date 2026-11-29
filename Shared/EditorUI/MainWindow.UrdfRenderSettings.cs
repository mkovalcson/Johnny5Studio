using System.Text.Json;
using System.Windows;

namespace ServoAnimator;

public partial class MainWindow
{
    private UrdfRenderSettingsWindow _urdfRenderWindow;

    private void UrdfRenderSettings_Click(object sender, RoutedEventArgs e)
    {
        if (_urdfRenderWindow != null)
        {
            if (_urdfRenderWindow.WindowState == WindowState.Minimized)
                _urdfRenderWindow.WindowState = WindowState.Normal;
            _urdfRenderWindow.Activate();
            return;
        }

        string root = ConfigRoot;
        string model = UrdfModelSettings.Load(root).SelectedFile;
        var window = new UrdfRenderSettingsWindow(root, model, _urdfConfig.Rendering, ApplyUrdfConfigurationToViews,
            defaults =>
            {
                defaults.Save(root, model);
                if (!PathsEqual(root, ConfigRoot) || !PathsEqual(model, UrdfModelSettings.Load(ConfigRoot).SelectedFile))
                    return;

                defaults.ApplyTo(_urdfConfig.Rendering);
                int separator = _savedConfigurationFingerprint?.IndexOf('\n') ?? -1;
                if (separator >= 0)
                {
                    // Preserve the saved baseline for any model edits still open in the other window.
                    var baseline = JsonSerializer.Deserialize<UrdfConfiguration>(_savedConfigurationFingerprint[(separator + 1)..]);
                    defaults.ApplyTo(baseline.Rendering);
                    MarkUrdfConfigurationSaved(JsonSerializer.Serialize(baseline));
                }
            }) { Owner = this };
        _urdfRenderWindow = window;
        window.Closed += (_, _) =>
        {
            _urdfRenderWindow = null;
            ApplyUrdfConfigurationToViews();
        };
        window.Show();
    }

    private UrdfConfiguration WithUrdfRenderPreview(UrdfConfiguration config, string model)
    {
        if (_urdfRenderWindow == null || !PathsEqual(ConfigRoot, _urdfRenderWindow.ConfigRoot) ||
            !PathsEqual(model, _urdfRenderWindow.ModelFile))
            return config;
        return config.WithRenderDefaults(_urdfRenderWindow.Preview);
    }
}
