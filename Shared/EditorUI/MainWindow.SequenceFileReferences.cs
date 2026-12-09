using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace ServoAnimator;

public partial class MainWindow
{
    private enum RepairFileKind { Audio, Video, TvMedia, LcdImage, BackdropImage, Scene, BackgroundPreset, Robot, Scenery, Prop, Sequence }
    private sealed record MissingSequenceFile(string Path, RepairFileKind Kind, string Location, Action<string> Assign);

    private List<MissingSequenceFile> FindMissingFileReferences(HashSet<string> editablePresets = null)
    {
        string root = ConfigRoot;
        var missing = ScanSequenceFiles(_doc, _jsonPath, editablePresets);
        foreach (var item in _movieItems.Where(item => !string.IsNullOrWhiteSpace(item.FilePath) && !File.Exists(item.FilePath)))
        {
            missing.Add(new(item.FilePath, RepairFileKind.Sequence, "Movie sequence", replacement =>
            {
                string file = ConfigPathService.Resolve(root, replacement);
                item.DurationSeconds = SequenceDurationFromPath(file);
                item.Description = SequenceDescriptionFromPath(file);
                item.FilePath = file;
            }));
        }
        return missing;
    }

    private List<MissingSequenceFile> ScanSequenceFiles(AnimationDocument document, string sequencePath, HashSet<string> editablePresets = null, bool applyToEditor = true)
    {
        string root = ConfigRoot;

        var missing = new List<MissingSequenceFile>();
        var existence = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);

        bool Exists(string reference)
        {
            if (!existence.TryGetValue(reference, out bool found))
            {
                found = ConfigPathService.TryResolve(root, reference, out string file) && File.Exists(file);
                existence.Add(reference, found);
            }
            return found;
        }
        void Add(string reference, RepairFileKind kind, string location, Action<string> assign, Func<string, bool> resolves = null)
        {
            if (!string.IsNullOrWhiteSpace(reference) && !(resolves ?? Exists)(reference))
                missing.Add(new(reference, kind, location, assign));
        }
        void Field(JsonObject settings, string name, RepairFileKind kind, string location, Action save,
            Func<string, bool> resolves = null)
        {
            if (settings == null) return;
            string key = settings.Select(p => p.Key).FirstOrDefault(k => k.Equals(name, StringComparison.OrdinalIgnoreCase));
            if (key == null || settings[key] is not JsonValue value || !value.TryGetValue<string>(out var reference)) return;
            Add(reference, kind, location, replacement =>
            {
                settings[key] = replacement;
                try { save(); }
                catch { settings[key] = reference; throw; }
            }, resolves);
        }
        bool Mode(JsonObject background, UrdfBackgroundMode mode)
        {
            return ProjectPackage.Get(background, "BackgroundMode") is JsonValue value &&
                (value.TryGetValue<string>(out var name) && name.Equals(mode.ToString(), StringComparison.OrdinalIgnoreCase) ||
                 value.TryGetValue<int>(out var number) && number == (int)mode);
        }
        void Background(JsonObject settings, string location, Action save)
        {
            var background = ProjectPackage.Get(settings, "Background") as JsonObject;
            if (Mode(background, UrdfBackgroundMode.Image) || Mode(background, UrdfBackgroundMode.MovingImage))
                Field(background, "BackgroundImage", RepairFileKind.BackdropImage, location, save);
            if (Mode(background, UrdfBackgroundMode.Urdf3D) && ProjectPackage.Get(background, "Stage") is JsonObject stage)
            {
                Field(stage, "ModelFile", RepairFileKind.Scenery, location, save);
                if (ProjectPackage.Get(stage, "Props") is JsonArray props)
                    foreach (var prop in props.OfType<JsonObject>())
                        Field(prop, "ModelFile", RepairFileKind.Prop, location, save);
            }
        }
        void Preset(string reference, RepairFileKind kind, string location, Action<string> assign)
        {
            Add(reference, kind, location, assign);
            if (string.IsNullOrWhiteSpace(reference) || !Exists(reference)) return;
            string file = ConfigPathService.Resolve(root, reference);
            JsonObject preset;
            try { preset = ProjectPackage.ReadObject(file); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or InvalidDataException) { return; }
            if (ProjectPackage.Get(preset, "Settings") is not JsonObject settings) return;
            Background(settings, location + " • " + Path.GetFileName(file), () =>
            {
                // Give this sequence its own repaired copy of a shared library preset.
                string replacement = file;
                if (editablePresets?.Contains(file) != true)
                    replacement = NewRepairDestination(root, RepairFolder(kind), Path.GetFileName(file));
                string temporary = replacement + "." + Guid.NewGuid().ToString("N") + ".tmp";
                try
                {
                    File.WriteAllText(temporary, preset.ToJsonString(ProjectPackage.JsonOptions));
                    File.Move(temporary, replacement, overwrite: replacement == file);
                }
                finally { if (File.Exists(temporary)) File.Delete(temporary); }
                editablePresets?.Add(replacement);
                assign(ConfigPathService.ToRelative(root, replacement));
            });
        }
        void Backdrop(JsonObject settings, string location, Action save)
        {
            string reference = ProjectPackage.Get(settings, "SceneFile") is JsonValue value && value.TryGetValue<string>(out var path) ? path : null;
            if (string.IsNullOrWhiteSpace(reference)) { Background(settings, location, save); return; }
            string key = settings.Select(p => p.Key).First(k => k.Equals("SceneFile", StringComparison.OrdinalIgnoreCase));
            Preset(reference, RepairFileKind.Scene, location, replacement =>
            {
                settings[key] = replacement;
                save();
            });
        }
        void Commands(IEnumerable<ServoCommand> commands)
        {
            foreach (var command in commands.OrderBy(c => c.OffsetSeconds))
            {
                string location = $"{ServoCommand.DisplayName(command.Servo)} at {command.OffsetSeconds:0.###} s";
                if (command.AudioTrim?.HiddenCommands is { } hidden) Commands(hidden);
                if (command.Servo == ServoNames.Play)
                {
                    Add(command.TextValue, RepairFileKind.Audio, location, replacement => command.TextValue = replacement,
                        reference => ResolveSequenceAudioPath(document, sequencePath ?? "", reference) != null);
                    if (command.VoiceConversion is { } voice)
                    {
                        Add(voice.SourcePath, RepairFileKind.Audio, location + " • voice source",
                            replacement => command.VoiceConversion = command.VoiceConversion with { SourcePath = replacement });
                        Add(voice.ConvertedPath, RepairFileKind.Audio, location + " • converted voice",
                            replacement => command.VoiceConversion = command.VoiceConversion with { ConvertedPath = replacement });
                    }
                    continue;
                }
                var servo = command.Servo;
                if (servo is not (ServoNames.VideoClip or ServoNames.TvShow or ServoNames.LcdShow or ServoNames.FireLaser or
                    ServoNames.UrdfBeam or ServoNames.URDFBackground or ServoNames.LoadBackdrop or ServoNames.URDFProp) ||
                    string.IsNullOrWhiteSpace(command.TextValue)) continue;
                JsonObject settings;
                try { settings = JsonNode.Parse(command.TextValue) as JsonObject; }
                catch (JsonException) { continue; }
                if (settings == null) continue;
                void Save() => command.TextValue = settings.ToJsonString();
                switch (servo)
                {
                    case ServoNames.VideoClip: Field(settings, "path", RepairFileKind.Video, location, Save); break;
                    case ServoNames.TvShow: Field(settings, "path", RepairFileKind.TvMedia, location, Save); break;
                    case ServoNames.LcdShow: Field(settings, "image", RepairFileKind.LcdImage, location, Save); break;
                    case ServoNames.URDFBackground:
                    case ServoNames.LoadBackdrop: Backdrop(settings, location, Save); break;
                    case ServoNames.URDFProp:
                        if (ProjectPackage.Get(settings, "Props") is JsonArray props)
                            foreach (var cue in props.OfType<JsonObject>())
                                Field(ProjectPackage.Get(cue, "Placement") as JsonObject, "ModelFile", RepairFileKind.Prop, location, Save);
                        break;
                    case ServoNames.FireLaser:
                    case ServoNames.UrdfBeam:
                        Field(settings, "sound", RepairFileKind.Audio, location, Save, reference =>
                            reference.Equals("none", StringComparison.OrdinalIgnoreCase) ||
                            (servo == ServoNames.FireLaser ? FireLaserCommand.BuiltInSounds.ContainsKey(reference)
                                : reference.Equals(BeamCommand.DefaultSound, StringComparison.OrdinalIgnoreCase)) ||
                            Exists(reference));
                        break;
                }
            }
        }

        string primary = string.IsNullOrWhiteSpace(document.AudioFilePath) ? document.AudioFile : document.AudioFilePath;
        Add(primary, RepairFileKind.Audio, "Sequence audio", replacement =>
        {
            if (applyToEditor) LoadAudio(ConfigPathService.Resolve(root, replacement));
            document.AudioFilePath = replacement;
            document.AudioFile = Path.GetFileName(replacement);
        }, reference => ResolveSequenceAudioPath(document, sequencePath ?? "", reference) != null);
        Add(document.UrdfRobotModelFile, RepairFileKind.Robot, "Sequence robot", replacement => document.UrdfRobotModelFile = replacement);
        if (document.UrdfSequenceSetup is { } setup)
        {
            var settings = JsonNode.Parse(setup.ToJson()).AsObject();
            Backdrop(settings, "Starting setup", () => document.UrdfSequenceSetup = BackdropCommand.Read(settings.ToJsonString()));
        }
        else
        {
            Preset(document.UrdfBackgroundFile, RepairFileKind.BackgroundPreset, "Starting backdrop",
                replacement => { document.UrdfBackgroundFile = replacement; if (applyToEditor) _sequenceBackgroundFile = null; });
            Add(document.UrdfSceneryModelFile, RepairFileKind.Scenery, "Starting scenery",
                replacement => document.UrdfSceneryModelFile = replacement);
        }
        Commands(document.Commands ?? []);
        return missing;
    }
}
