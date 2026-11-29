using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using NAudio.Wave;

namespace ServoAnimator;

internal sealed class VrBodyRecordingAudioSettings
{
    public bool RecordMicrophone { get; set; }
    public bool ConvertOnKeep { get; set; }
    public string Microphone { get; set; }
    public int MicrophoneOccurrence { get; set; }
    public ApplioVoiceSettings Applio { get; set; } = new();

    private static string SettingsFile(string root) => Path.Combine(root, "VR", "BodyRecordingAudio.json");

    internal static VrBodyRecordingAudioSettings Load(string root)
    {
        string file = SettingsFile(root);
        return File.Exists(file)
            ? JsonSerializer.Deserialize<VrBodyRecordingAudioSettings>(File.ReadAllText(file)) ?? new()
            : new();
    }

    internal void Save(string root)
    {
        string file = SettingsFile(root);
        Directory.CreateDirectory(Path.GetDirectoryName(file));
        string temporary = file + ".tmp";
        File.WriteAllText(temporary, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
        File.Move(temporary, file, overwrite: true);
    }

    internal sealed record Device(int Index, string Name, int Occurrence)
    {
        public string Display => Occurrence == 0 ? Name : $"{Name} ({Occurrence + 1})";
    }

    internal static Device[] GetDevices()
    {
        var available = new List<Device>();
        var counts = new Dictionary<string, int>(StringComparer.Ordinal);
        for (int i = 0; i < WaveIn.DeviceCount; i++)
        {
            string name = WaveIn.GetCapabilities(i).ProductName;
            int occurrence = counts.GetValueOrDefault(name);
            available.Add(new Device(i, name, occurrence));
            counts[name] = occurrence + 1;
        }
        return available.ToArray();
    }

    internal Device FindDevice(Device[] available) =>
        string.IsNullOrEmpty(Microphone) ? available.FirstOrDefault()
        : available.FirstOrDefault(d => d.Name == Microphone && d.Occurrence == MicrophoneOccurrence);
}

internal sealed class VrBodyRecordingAudioWindow : Window
{
    internal VrBodyRecordingAudioWindow(Window owner, string config, FolderSettings folders, VrBodyRecordingAudioSettings settings)
    {
        Owner = owner;
        Title = "VR Body Recording Audio";
        Width = 590;
        MaxHeight = SystemParameters.WorkArea.Height;
        SizeToContent = SizeToContent.Height;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        SetResourceReference(BackgroundProperty, "AppBackground");
        SetResourceReference(ForegroundProperty, "PrimaryText");
        HelpSystem.EnableContextHelp(this, "recording-audio");

        var panel = new StackPanel { Margin = new Thickness(16) };
        Content = new ScrollViewer { Content = panel, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        var record = new CheckBox { Content = "Record microphone with VR body takes", IsChecked = settings.RecordMicrophone, Margin = new Thickness(0, 0, 0, 8) };
        panel.Children.Add(record);
        var audio = new StackPanel();
        panel.Children.Add(audio);
        var devices = VrBodyRecordingAudioSettings.GetDevices();
        var microphone = new ComboBox { ItemsSource = devices, DisplayMemberPath = "Display", SelectedItem = settings.FindDevice(devices) };
        audio.Children.Add(new Label { Content = "Microphone", Target = microphone, Padding = new Thickness(0, 0, 0, 4) });
        audio.Children.Add(microphone);
        var convert = new CheckBox
        {
            Content = new TextBlock
            {
                Text = "Automatically Convert Voice when Recording Finishes and you select \"Keep Take\"",
                TextWrapping = TextWrapping.Wrap
            },
            IsChecked = settings.ConvertOnKeep, Margin = new Thickness(0, 10, 0, 6)
        };
        audio.Children.Add(convert);
        var applio = new ApplioSettingsPanel(folders);
        applio.SetSettings(settings.Applio, refresh: false);
        audio.Children.Add(applio);

        void Update()
        {
            audio.Visibility = record.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
            applio.Visibility = convert.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
            if (audio.Visibility == Visibility.Visible && applio.Visibility == Visibility.Visible) applio.RefreshFolders();
        }
        record.Checked += (_, _) => Update();
        record.Unchecked += (_, _) => Update();
        convert.Checked += (_, _) => Update();
        convert.Unchecked += (_, _) => Update();
        Update();
        var status = new TextBlock { TextWrapping = TextWrapping.Wrap };
        panel.Children.Add(status);
        if (devices.Length == 0) status.Text = "No microphone detected.";
        var buttons = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 12, 0, 0) };
        var save = new Button { Content = "Save", MinWidth = 80, IsDefault = true, Margin = new Thickness(0, 0, 8, 0) };
        buttons.Children.Add(save);
        buttons.Children.Add(new Button { Content = "Cancel", MinWidth = 80, IsCancel = true });
        panel.Children.Add(buttons);
        save.Click += (_, _) =>
        {
            var device = microphone.SelectedItem as VrBodyRecordingAudioSettings.Device;
            if (record.IsChecked == true && device == null)
            {
                status.Text = "Select a microphone before turning on voice recording.";
                return;
            }
            try
            {
                new VrBodyRecordingAudioSettings
                {
                    RecordMicrophone = record.IsChecked == true,
                    ConvertOnKeep = convert.IsChecked == true,
                    Microphone = device?.Name,
                    MicrophoneOccurrence = device?.Occurrence ?? 0,
                    Applio = applio.Settings
                }.Save(config);
                DialogResult = true;
            }
            catch (Exception ex) { status.Text = "Could not save recording audio settings: " + ex.Message; }
        };
    }
}
