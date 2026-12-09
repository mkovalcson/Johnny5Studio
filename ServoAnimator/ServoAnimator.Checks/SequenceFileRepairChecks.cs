using System.Collections;
using System.IO;
using System.Reflection;
using ServoAnimator;

internal static partial class Program
{
    private static void SequenceFileRepairChecks()
    {
        var app = new App();
        app.InitializeComponent();
        DisableTestStartup(app);
        string workspace = Path.Combine(Path.GetTempPath(), "J5Repair-" + Guid.NewGuid().ToString("N"));
        string root = Path.Combine(workspace, "Config");
        Directory.CreateDirectory(root);
        var window = new MainWindow();
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
        var type = typeof(MainWindow);
        type.GetField("_folders", flags).SetValue(window, new FolderSettings { ConfigFolder = root });
        var video = new ServoCommand { Servo = ServoNames.VideoClip, TextValue = """{"path":"old.mp4","volume":34}""" };
        var lcd = new ServoCommand { Servo = ServoNames.LcdShow, TextValue = """{"image":"screen.png"}""" };
        var laser = new ServoCommand { Servo = ServoNames.FireLaser, TextValue = """{"sound":"medium"}""" };
        var prop = new ServoCommand { Servo = ServoNames.URDFProp, TextValue = """{"Props":[{"Placement":{"ModelFile":"missing-prop.urdf"}}]}""" };
        var audio = new ServoCommand { Servo = ServoNames.Play, TextValue = "speech.wav" };
        string scene = "LibraryScenes/scene.json";
        Directory.CreateDirectory(Path.Combine(root, "LibraryScenes"));
        string originalPreset = """{"Name":"Scene","Settings":{"Background":{"BackgroundMode":"Image","BackgroundImage":"missing-room.png"}}}""";
        File.WriteAllText(Path.Combine(root, scene), originalPreset);
        var document = new AnimationDocument { Commands = new() { video, lcd, laser, prop, audio }, UrdfBackgroundFile = scene };
        type.GetField("_doc", flags).SetValue(window, document);
        try
        {
            object[] Find() => ((IEnumerable)type.GetMethod("FindMissingFileReferences", flags)
                .Invoke(window, new object[] { new HashSet<string>(StringComparer.OrdinalIgnoreCase) })).Cast<object>().ToArray();
            object Get(object item, string key) => item.GetType().GetProperty(key).GetValue(item);
            string Name(object item) => (string)Get(item, "Path");
            string Assign(object item, string source)
            {
                var import = type.GetMethod("ImportRepairFile", BindingFlags.Static | BindingFlags.NonPublic);
                string replacement = (string)import.Invoke(null, new[] { root, Get(item, "Kind"), source });
                ((Action<string>)Get(item, "Assign"))(replacement);
                return replacement;
            }
            var pending = Find();
            Check(pending.Select(Name).ToHashSet().SetEquals(new[] { "old.mp4", "screen.png", "missing-prop.urdf", "speech.wav", "missing-room.png" }),
                "The scan finds missing command and preset files and skips built-in sound selections.");
            string external = Path.Combine(workspace, "replacement.mp4");
            File.WriteAllText(external, "video bytes");
            string replacement = Assign(pending.Single(x => Name(x) == "old.mp4"), external);
            Check(replacement == Path.Combine("VideoMedia", "replacement.mp4") &&
                File.ReadAllText(Path.Combine(root, replacement)) == File.ReadAllText(external),
                "External video is copied to its media folder and stored relatively.");
            Check(video.TextValue.Contains("\"volume\":34") && Find().Any(x => Name(x) == "screen.png"),
                "The applied item preserves existing settings while the remaining items stay pending.");
            string inside = Path.Combine(root, "room.png");
            File.WriteAllText(inside, "picture bytes");
            Check(Assign(pending.Single(x => Name(x) == "missing-room.png"), inside) == "room.png",
                "A selected file inside Config is reused in place.");
            Check(document.UrdfBackgroundFile != scene && File.ReadAllText(Path.Combine(root, scene)) == originalPreset &&
                File.ReadAllText(Path.Combine(root, document.UrdfBackgroundFile)).Contains("room.png"),
                "Repairing a preset dependency creates a sequence-specific copy.");
            Check(!Find().Any(x => Name(x) is "old.mp4" or "missing-room.png"), "The next scan clears completed items.");

            string activePath = Path.Combine(root, "Active.json");
            new AnimationDocument().Save(activePath);
            string laterPath = Path.Combine(root, "Later.json");
            new AnimationDocument { Commands = new() { new() { Servo = ServoNames.Play, TextValue = "later-audio.wav" } } }.Save(laterPath);
            string absent = Path.Combine(root, "Absent.json");
            var movieCheck = type.GetMethod("FindMovieFileIssues", flags);
            object[] MovieIssues() => ((IEnumerable)movieCheck.Invoke(window,
                new object[] { new[] { activePath, laterPath, absent }, root, activePath, document,
                    new HashSet<string>(StringComparer.OrdinalIgnoreCase) })).Cast<object>().ToArray();
            var issues = MovieIssues();
            object MovieField(object issue, string name) => issue.GetType().GetProperty(name,
                BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic).GetValue(issue);
            bool Missing(object issue, string leaf) => Path.GetFileName((string)MovieField(issue, "MissingPath")) == leaf;
            Check(issues.Any(issue => Missing(issue, "screen.png")), "Movie preflight includes unsaved edits in the active sequence.");
            var later = issues.Single(issue => Missing(issue, "later-audio.wav"));
            Check((string)MovieField(later, "SequencePath") == laterPath, "Movie preflight checks asset references in unopened sequences.");
            Check(issues.Any(issue => Missing(issue, "Absent.json")), "Movie preflight identifies missing sequence files.");

            string replacementAudio = Path.Combine(root, "later-replacement.wav");
            File.WriteAllText(replacementAudio, "placeholder audio");
            var issueGroup = Array.CreateInstance(later.GetType(), 1);
            issueGroup.SetValue(later, 0);
            var saveRepair = type.GetMethod("SaveMovieSequenceRepair", BindingFlags.Static | BindingFlags.NonPublic);
            saveRepair.Invoke(null, new object[] { root, later, issueGroup, "later-replacement.wav" });
            Check(AnimationDocument.Load(laterPath).Commands.Single().TextValue == "later-replacement.wav" &&
                document.Commands.Single(command => command.Servo == ServoNames.Play).TextValue == "speech.wav",
                "Repair saves the selected unopened sequence and preserves the open sequence's edits.");
            Check(!MovieIssues().Any(issue => Missing(issue, "later-audio.wav")), "Completed repair disappears from the report.");
            bool staleRejected = false;
            try { saveRepair.Invoke(null, new object[] { root, later, issueGroup, "different.wav" }); }
            catch (TargetInvocationException ex) when (ex.InnerException is IOException) { staleRejected = true; }
            Check(staleRejected && AnimationDocument.Load(laterPath).Commands.Single().TextValue == "later-replacement.wav",
                "A stale movie report cannot overwrite changes made after it was prepared.");
        }
        finally
        {
            app.Shutdown();
            Directory.Delete(workspace, recursive: true);
        }
    }
}
