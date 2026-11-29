using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;

namespace ServoAnimator;

internal sealed record ApplioVoiceSettings
{
    // Read the earlier recording-window setting for migration to Paths.json.
    [JsonPropertyName("Folder")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string LegacyFolder { get; init; }
    public string Model { get; init; } = @"logs\ShortCircuit1\ShortCircuit1_500e_29000s.pth";
    public int Pitch { get; init; }
    public string Index { get; init; } = @"logs\ShortCircuit1\ShortCircuit1.index";
}

internal sealed class ApplioSettingsPanel : GroupBox
{
    private readonly FolderSettings _folders;
    private readonly TextBox _applioFolder = new() { IsReadOnly = true, MinWidth = 180 };
    private readonly ComboBox _voiceModelFolder = new();
    private readonly ComboBox _voiceModel = new();
    private readonly ComboBox _voiceIndex = new();
    private readonly TextBlock _voicePathStatus = new() { TextWrapping = TextWrapping.Wrap };
    private readonly Slider _voicePitch = new()
    {
        Minimum = -24, Maximum = 24, TickFrequency = 1, IsSnapToTickEnabled = true,
        AutoToolTipPlacement = System.Windows.Controls.Primitives.AutoToolTipPlacement.TopLeft
    };
    private bool _updatingVoicePaths;
    internal ApplioVoiceSettings Settings { get; private set; } = new();
    internal string Installation => _folders.ApplioFolderOrDefault;
    internal bool HasSelection => _voiceModel.SelectedItem != null && _voiceIndex.SelectedItem != null;

    internal ApplioSettingsPanel(FolderSettings folders)
    {
        _folders = folders;
        Header = "Applio Configuration";
        HelpSystem.SetTopic(this, "recording-audio");
        var fields = new StackPanel { Margin = new Thickness(8, 4, 8, 8) };
        Content = fields;
        var folderRow = new DockPanel();
        var browse = new Button { Content = "Browse…", Margin = new Thickness(6, 0, 0, 0) };
        DockPanel.SetDock(browse, Dock.Right);
        folderRow.Children.Add(browse);
        folderRow.Children.Add(_applioFolder);
        AddField("Applio folder", folderRow, _applioFolder);
        AddField("Model folder in Applio logs", _voiceModelFolder, _voiceModelFolder);
        AddField("Voice model (.pth)", _voiceModel, _voiceModel);
        AddField("Voice index (.index)", _voiceIndex, _voiceIndex);
        var pitchRow = new DockPanel { ToolTip = "Pitch shift in semitones" };
        var pitchValue = new TextBlock { Text = "0 semitones", HorizontalAlignment = HorizontalAlignment.Center };
        var minimum = new TextBlock { Text = "-24", Margin = new Thickness(0, 0, 8, 0) };
        var maximum = new TextBlock { Text = "+24", Margin = new Thickness(8, 0, 0, 0) };
        DockPanel.SetDock(minimum, Dock.Left);
        DockPanel.SetDock(maximum, Dock.Right);
        pitchRow.Children.Add(minimum);
        pitchRow.Children.Add(maximum);
        pitchRow.Children.Add(_voicePitch);
        _voicePitch.ValueChanged += (_, e) =>
        {
            int pitch = (int)Math.Round(e.NewValue);
            pitchValue.Text = pitch.ToString("+0;-0;0") + " semitones";
            Settings = Settings with { Pitch = pitch };
        };
        AddField("Pitch", pitchRow, _voicePitch);
        fields.Children.Add(pitchValue);
        fields.Children.Add(_voicePathStatus);

        void AddField(string label, FrameworkElement row, Control target)
        {
            fields.Children.Add(new Label { Content = label, Target = target, Padding = new Thickness(0, 4, 0, 2) });
            fields.Children.Add(row);
        }

        browse.Click += (_, _) =>
        {
            var dialog = new OpenFolderDialog
            {
                Title = "Select the Applio installation folder",
                InitialDirectory = Directory.Exists(Installation) ? Installation : ""
            };
            if (dialog.ShowDialog(Window.GetWindow(this)) != true) return;
            try
            {
                if (!string.Equals(dialog.FolderName, Installation, StringComparison.OrdinalIgnoreCase))
                    _folders.SaveApplioFolder(dialog.FolderName);
                RefreshFolders();
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or ArgumentException)
            {
                _voicePathStatus.Text = "Could not save the Applio folder: " + ex.Message;
            }
        };
        _voiceModelFolder.SelectionChanged += (_, _) =>
        {
            if (_updatingVoicePaths) return;
            Settings = Settings with { Model = "", Index = "" };
            RefreshVoiceFiles();
        };
        _voiceModel.SelectionChanged += (_, _) =>
        {
            if (!_updatingVoicePaths) Settings = Settings with { Model = SelectedVoiceFile(_voiceModel) };
        };
        _voiceIndex.SelectionChanged += (_, _) =>
        {
            if (!_updatingVoicePaths) Settings = Settings with { Index = SelectedVoiceFile(_voiceIndex) };
        };
    }

    internal void SetSettings(ApplioVoiceSettings settings, bool refresh = true)
    {
        settings ??= new();
        Settings = settings with { LegacyFolder = null, Pitch = Math.Clamp(settings.Pitch, (int)_voicePitch.Minimum, (int)_voicePitch.Maximum) };
        _voicePitch.Value = Settings.Pitch;
        if (refresh) RefreshFolders();
    }

    internal void RefreshFolders()
    {
        _applioFolder.Text = Installation;
        _applioFolder.ToolTip = _applioFolder.Text;
        if (!UpdateVoiceChoices(() =>
        {
            _voiceModelFolder.ItemsSource = null;
            _voiceModel.ItemsSource = null;
            _voiceIndex.ItemsSource = null;
            string logs = Path.Combine(_applioFolder.Text, "logs");
            string[] folders = Path.IsPathFullyQualified(logs) && Directory.Exists(logs)
                ? Directory.GetDirectories(logs).Select(Path.GetFileName).Order(StringComparer.OrdinalIgnoreCase).ToArray()
                : [];
            _voiceModelFolder.ItemsSource = folders;
            string savedFile = string.IsNullOrEmpty(Settings.Model) ? Settings.Index : Settings.Model;
            string savedFolder = Path.GetFileName(Path.GetDirectoryName(savedFile ?? ""));
            _voiceModelFolder.SelectedItem = folders.FirstOrDefault(f => string.Equals(f, savedFolder, StringComparison.OrdinalIgnoreCase))
                ?? (string.IsNullOrEmpty(savedFolder) && folders.Length == 1 ? folders[0] : null);
        })) return;
        RefreshVoiceFiles();
        if (_voiceModelFolder.Items.Count == 0 && string.IsNullOrEmpty(_voicePathStatus.Text))
            _voicePathStatus.Text = "No model folders found under the selected Applio folder's logs directory.";
    }

    private void RefreshVoiceFiles()
    {
        if (!UpdateVoiceChoices(() =>
        {
            _voiceModel.ItemsSource = null;
            _voiceIndex.ItemsSource = null;
            string folder = _voiceModelFolder.SelectedItem as string;
            string path = folder == null ? null : Path.Combine(Installation, "logs", folder);
            Populate(_voiceModel, ".pth", Settings.Model);
            Populate(_voiceIndex, ".index", Settings.Index);

            void Populate(ComboBox box, string extension, string saved)
            {
                string[] files = path != null && Directory.Exists(path)
                    ? Directory.GetFiles(path).Where(f => Path.GetExtension(f).Equals(extension, StringComparison.OrdinalIgnoreCase))
                        .Select(Path.GetFileName).Order(StringComparer.OrdinalIgnoreCase).ToArray()
                    : [];
                box.ItemsSource = files;
                box.SelectedItem = files.FirstOrDefault(f => string.Equals(f, Path.GetFileName(saved), StringComparison.OrdinalIgnoreCase))
                    ?? (string.IsNullOrEmpty(saved) && files.Length == 1 ? files[0] : null);
            }
        })) return;
        if (_voiceModel.SelectedItem != null || _voiceIndex.SelectedItem != null)
            Settings = Settings with { Model = SelectedVoiceFile(_voiceModel) ?? Settings.Model,
                Index = SelectedVoiceFile(_voiceIndex) ?? Settings.Index };
    }

    private string SelectedVoiceFile(ComboBox box) => _voiceModelFolder.SelectedItem is string folder && box.SelectedItem is string file
        ? Path.Combine("logs", folder, file) : null;

    private bool UpdateVoiceChoices(Action update)
    {
        _updatingVoicePaths = true;
        _voicePathStatus.Text = "";
        try { update(); return true; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            _voicePathStatus.Text = "Could not read Applio folders: " + ex.Message;
            return false;
        }
        finally { _updatingVoicePaths = false; }
    }
}

internal sealed partial class ControllerRecordingWindow
{
    private readonly FolderSettings _voiceFolders;
    private ApplioSettingsPanel _voicePaths;
    internal ApplioVoiceSettings VoiceSettings => _voicePaths.Settings;

    private void AddApplioControls()
    {
        _voicePaths = new ApplioSettingsPanel(_voiceFolders)
        {
            Margin = new Thickness(18, 0, 0, 10), Visibility = Visibility.Collapsed
        };
        _setup.Children.Add(_voicePaths);
        _recordAudio.Checked += (_, _) => UpdateVoicePathVisibility();
        _recordAudio.Unchecked += (_, _) => UpdateVoicePathVisibility();
        _convertVoice.Checked += (_, _) => UpdateVoicePathVisibility();
        _convertVoice.Unchecked += (_, _) => UpdateVoicePathVisibility();
    }

    private void SetVoiceSettings(ApplioVoiceSettings settings)
    {
        if (_voiceFolders.ApplioFolder == null && !string.IsNullOrWhiteSpace(settings?.LegacyFolder))
        {
            try { _voiceFolders.SaveApplioFolder(settings.LegacyFolder); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or ArgumentException)
            {
                SetStatus("Could not migrate the previous Applio folder to Set Folders: " + ex.Message);
            }
        }
        _voicePaths.SetSettings(settings, refresh: _voicePaths.Visibility == Visibility.Visible);
    }

    private void UpdateVoicePathVisibility()
    {
        bool show = RecordAudio && AutomaticallyConvertVoice;
        _voicePaths.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        if (show) _voicePaths.RefreshFolders();
    }
}
