using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

namespace ServoAnimator;

internal sealed class TimelineVoiceConversionWindow : Window
{
    private readonly ApplioSettingsPanel _settings;
    private readonly TextBlock _status = new() { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 0) };
    private readonly MediaPlayer _player = new();
    private bool _converting;

    internal string Source { get; private set; }
    internal string Converted { get; private set; }
    internal ApplioVoiceSettings ConvertedWith { get; private set; }
    internal bool UseConverted { get; private set; }

    internal TimelineVoiceConversionWindow(Window owner, FolderSettings folders, ApplioVoiceSettings settings,
        string original, AudioVoiceConversion prior, Func<string> prepareSource)
    {
        Owner = owner;
        Title = "Convert Voice with Applio";
        Width = 620;
        MaxHeight = SystemParameters.WorkArea.Height;
        SizeToContent = SizeToContent.Height;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        SetResourceReference(BackgroundProperty, "AppBackground");
        SetResourceReference(ForegroundProperty, "PrimaryText");
        HelpSystem.EnableContextHelp(this, "recording-audio");
        var content = new StackPanel { Margin = new Thickness(16) };
        Content = new ScrollViewer { Content = content, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };

        content.Children.Add(new TextBlock { Text = "Source audio · " + Path.GetFileName(original), TextWrapping = TextWrapping.Wrap });
        if (prior != null)
            content.Children.Add(new TextBlock
            {
                Text = $"Previous conversion\n{prior.Model}\n{prior.Index}\nPitch {prior.Pitch:+0;-0;0} semitones",
                TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 0)
            });
        _settings = new ApplioSettingsPanel(folders) { Margin = new Thickness(0, 10, 0, 8) };
        _settings.SetSettings(settings);
        content.Children.Add(_settings);

        var actions = new WrapPanel();
        var comparison = new UniformGrid { Columns = 2, Margin = new Thickness(0, 10, 0, 0) };
        var originalActions = new WrapPanel();
        var convertedActions = new WrapPanel();
        comparison.Children.Add(originalActions);
        comparison.Children.Add(convertedActions);
        AddButton(originalActions, "Play original", () => Preview(Source ?? original));
        var useOriginal = AddButton(originalActions, "Use original", () => Choose(false));
        useOriginal.IsEnabled = convertedActions.IsEnabled = false;
        AddButton(actions, "Convert", async () =>
        {
            if (!_settings.HasSelection)
            {
                _status.Text = "Select a voice model and index first.";
                return;
            }
            _player.Close();
            _converting = true;
            actions.IsEnabled = _settings.IsEnabled = comparison.IsEnabled = false;
            _status.Text = "Converting from the original audio…";
            try
            {
                var request = _settings.Settings;
                string source = prepareSource();
                string result = await RecordedVoiceConverter.ConvertAsync(source, _settings.Installation, request);
                Source = source;
                Converted = result;
                ConvertedWith = request;
                useOriginal.IsEnabled = convertedActions.IsEnabled = true;
                _status.Text = Path.GetFileName(result) + " is ready to preview.";
            }
            catch (Exception ex) { _status.Text = "Conversion failed: " + ex.Message; }
            finally
            {
                _converting = false;
                actions.IsEnabled = _settings.IsEnabled = comparison.IsEnabled = true;
            }
        });
        content.Children.Add(actions);
        content.Children.Add(_status);

        content.Children.Add(comparison);
        AddButton(convertedActions, "Play converted", () => Preview(Converted));
        AddButton(convertedActions, "Use converted", () => Choose(true));
        AddButton(actions, "Stop preview", () => _player.Close());
        AddButton(actions, "Cancel", () => Close()).IsCancel = true;

        _player.MediaFailed += (_, e) => _status.Text = "Preview failed: " + e.ErrorException.Message;
        Closing += (_, e) => e.Cancel = _converting;
        Closed += (_, _) => _player.Close();
    }

    private static Button AddButton(Panel panel, string label, Action clicked)
    {
        var button = new Button { Content = label, Margin = new Thickness(0, 0, 6, 6), Padding = new Thickness(8, 4, 8, 4) };
        button.Click += (_, _) => clicked();
        panel.Children.Add(button);
        return button;
    }

    private void Preview(string path)
    {
        if (string.IsNullOrWhiteSpace(path)) return;
        _player.Close();
        _player.Open(new Uri(path, UriKind.Absolute));
        _player.Play();
    }

    private void Choose(bool converted)
    {
        UseConverted = converted;
        DialogResult = true;
    }
}
