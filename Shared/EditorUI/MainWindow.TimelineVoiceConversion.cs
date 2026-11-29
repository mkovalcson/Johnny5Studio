using System.IO;
using System.Text.Json;
using System.Windows;
using NAudio.Wave;

namespace ServoAnimator;

public partial class MainWindow
{
    private void ConvertTimelineAudio(AudioClipVisual clip)
    {
        if (!ApplyOpenCommandEditor()) return;
        if (IsRunning) PausePlayback();

        var document = _doc;
        string root = ConfigRoot;
        string current = clip == null ? _audioPath : ResolveAudioPath(clip.Command.TextValue);
        var command = clip?.Command ?? new ServoCommand
        {
            Servo = ServoNames.Play, TextValue = current, OffsetSeconds = _audioOffset
        };
        if (clip != null && !document.Commands.Contains(command)) return;

        string stored = command.TextValue;
        var prior = command.VoiceConversion;
        if (prior != null && current != null &&
            !SameAudio(root, current, prior.SourcePath) && !SameAudio(root, current, prior.ConvertedPath))
            prior = null;

        try
        {
            string source = prior == null ? FindOriginalVoiceAudio(current) : ResolveAudioPath(prior.SourcePath);
            if (source == null)
                throw new FileNotFoundException(prior == null ? "The original audio was not found. Restore it before conversion."
                    : "The original audio was not found: " + prior.SourcePath);

            var settings = prior == null ? DefaultVoiceConversionSettings(root)
                : new ApplioVoiceSettings { Model = prior.Model, Index = prior.Index, Pitch = prior.Pitch };
            var dialog = new TimelineVoiceConversionWindow(this, _folders ??= new FolderSettings(), settings,
                source, prior, () => LibraryAudioImport.ImportIntoConfig(root, source, out _));
            if (dialog.ShowDialog() != true) return;

            if (!ReferenceEquals(document, _doc) || !string.Equals(root, ConfigRoot, StringComparison.OrdinalIgnoreCase) ||
                (clip == null ? _audioPath != current : !document.Commands.Contains(command) || command.TextValue != stored))
            {
                ShowStatus("The audio cue changed while converting. The timeline was left as it was.");
                return;
            }

            string chosen = dialog.UseConverted ? dialog.Converted : dialog.Source;
            ValidateVoiceDuration(command, chosen);
            PushUndo("Choose Applio audio");
            if (clip == null)
                EnsureAudioCommand(new AudioClipVisual { Command = command });
            ApplyVoiceConversion(command, dialog.Source, dialog.Converted, dialog.ConvertedWith, dialog.UseConverted);
            if (RefreshAfterEdit()) ShowStatus($"Audio cue now plays {Path.GetFileName(chosen)}. Save the sequence to keep this choice.");
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, "Convert Voice with Applio", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private static string FindOriginalVoiceAudio(string path)
    {
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path)) return null;
        string name = Path.GetFileNameWithoutExtension(path);
        if (!name.EndsWith("_j5", StringComparison.OrdinalIgnoreCase) ||
            !Path.GetExtension(path).Equals(".wav", StringComparison.OrdinalIgnoreCase))
            return path;
        string original = Path.Combine(Path.GetDirectoryName(path), name[..^3] + ".wav");
        return File.Exists(original) ? original : null;
    }

    private static bool SameAudio(string root, string fullPath, string stored) =>
        ConfigPathService.TryResolve(root, stored, out string path) &&
        string.Equals(fullPath, path, StringComparison.OrdinalIgnoreCase);

    private static ApplioVoiceSettings DefaultVoiceConversionSettings(string root)
    {
        try
        {
            string file = Path.Combine(root, "ControllerRecordingSettings.json");
            if (File.Exists(file))
            {
                var recording = JsonSerializer.Deserialize<RecordingWindowSettings>(File.ReadAllText(file));
                if (recording?.Version == 1 && recording.Applio != null) return recording.Applio;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException) { }
        return new ApplioVoiceSettings();
    }

    private static void ValidateVoiceDuration(ServoCommand command, string path)
    {
        if (command.AudioTrim is not { } trim) return;
        using var reader = new AudioFileReader(path);
        double seconds = reader.TotalTime.TotalSeconds;
        if (trim.Start >= seconds || trim.EndCommitted && trim.EndSeconds > seconds + .001)
            throw new InvalidDataException("The audio is shorter than the cue's Skip to / End at setting. Adjust the audio timing before choosing it.");
    }

    private void ApplyVoiceConversion(ServoCommand command, string source, string converted, ApplioVoiceSettings settings, bool useConverted)
    {
        string original = ConfigPathService.ToRelative(ConfigRoot, source);
        string result = ConfigPathService.ToRelative(ConfigRoot, converted);
        command.VoiceConversion = new AudioVoiceConversion(original, result, settings.Model, settings.Index, settings.Pitch);
        command.TextValue = useConverted ? result : original;
        command.Reason = Path.GetFileName(command.TextValue);
    }
}
