using System.IO;
using System.Windows;
using NAudio.Wave;

namespace ServoAnimator;

public partial class MainWindow
{
    private TakeAudioCapture _vrBodyMicrophone;
    private string _vrBodyAudioPath;
    private VrBodyRecordingAudioSettings _vrBodyAudioSettings;
    private string _vrBodyApplioFolder;

    private void VrBodyRecordingAudio_Click(object sender, RoutedEventArgs e) => OpenVrBodyRecordingAudio();

    private void OpenVrBodyRecordingAudio()
    {
        if (_vrRecording || _vrReplayCommands != null || _recordingWindow != null)
        {
            ShowStatus("Stop recording or replay before changing the VR body recording audio settings.");
            return;
        }
        if (OwnedWindows.Cast<Window>().Any(w => w.IsVisible && w != _head)) return;
        if (IsRunning) PausePlayback();
        try
        {
            var settings = VrBodyRecordingAudioSettings.Load(ConfigRoot);
            new VrBodyRecordingAudioWindow(this, ConfigRoot, _folders ??= new FolderSettings(), settings).ShowDialog();
        }
        catch (Exception ex) { ShowStatus("Could not open VR body recording audio settings: " + ex.Message); }
    }

    private void BeginVrBodyAudio()
    {
        _vrBufferedAudioLead=0;_vrBufferedAudioDuration=0;
        _vrBodyAudioSettings = VrBodyRecordingAudioSettings.Load(ConfigRoot);
        if (!_vrBodyAudioSettings.RecordMicrophone) return;
        if (string.IsNullOrWhiteSpace(_jsonPath) || !ConfigPathService.IsWithin(ConfigRoot, _jsonPath))
            throw new InvalidOperationException("Save and name the sequence before recording microphone audio.");

        var device = _vrBodyAudioSettings.FindDevice(VrBodyRecordingAudioSettings.GetDevices());
        if (device == null)
            throw new InvalidOperationException("The selected microphone is unavailable. Choose another in VR Body Recording Audio.");
        _vrBodyApplioFolder = (_folders ??= new FolderSettings()).ApplioFolderOrDefault;
        _vrBodyMicrophone = new TakeAudioCapture();
        _vrBodyMicrophone.Monitor(device.Index);
        _vrBodyAudioPath = _vrBodyMicrophone.BeginTake(Path.GetDirectoryName(_jsonPath), Path.GetFileNameWithoutExtension(_jsonPath));
    }

    private string FinishVrBodyAudio()
    {
        var capture = _vrBodyMicrophone;
        _vrBodyMicrophone = null;
        if (capture == null) return "";
        string error = capture.Error;
        try
        {
            capture.Dispose();
            if (_vrBodyAudioPath != null)
            {
                using var wave = new WaveFileReader(_vrBodyAudioPath);
                if (wave.Length <= 0) error ??= "the microphone WAV was empty";
                else return error == null ? "" : " Microphone stopped early: " + error;
            }
        }
        catch (Exception ex) { error = ex.Message; }
        DiscardVrBodyAudio();
        return error == null ? "" : " No audio kept: " + error;
    }

    private void DiscardVrBodyAudio()
    {
        string path = _vrBodyAudioPath;
        var capture = _vrBodyMicrophone;
        _vrBodyAudioPath = null;
        _vrBodyMicrophone = null;
        _vrBodyAudioSettings = null;
        _vrBodyApplioFolder = null;
        try { capture?.Dispose(); }
        catch (Exception ex) { ShowStatus("Could not stop microphone: " + ex.Message); }
        try { if (path != null) File.Delete(path); }
        catch (Exception ex) { ShowStatus("Could not remove discarded audio: " + ex.Message); }
    }

    private ServoCommand CreateVrBodyAudioCue(IEnumerable<ServoCommand> existing)
    {
        if (_vrBodyAudioPath == null) return null;
        // Preserve authored Play cues when overdubbing. A new audio cue cannot
        // share the same millisecond with another Play command.
        double start = _vrRecordingStart;
        var occupied = existing.Where(c => c.Servo == ServoNames.Play)
            .Select(c => ServoCommand.TimeKey(c.OffsetSeconds)).ToHashSet();
        while (occupied.Contains(start)) start = ServoCommand.TimeKey(start + .001);
        return new ServoCommand
        {
            Servo = ServoNames.Play, OffsetSeconds = start,
            TextValue = ConfigPathService.ToRelative(ConfigRoot, _vrBodyAudioPath),
            Reason = Path.GetFileName(_vrBodyAudioPath),
            AudioTakeId = Guid.NewGuid().ToString("N"),
            AudioTrim = new AudioTrimSettings { CommandsLinked = true, SkipCommitted=_vrBufferedAudioLead>0, SkipSeconds=_vrBufferedAudioLead, EndCommitted=_vrBufferedAudioDuration>0, EndSeconds=_vrBufferedAudioDuration>0?_vrBufferedAudioLead+_vrBufferedAudioDuration:null }
        };
    }
}
