using System.IO;
using System.Reflection;
using ServoAnimator;

internal static partial class Program
{
    private static void MovieHardwareOutputChecks()
    {
        var app = new App();
        app.InitializeComponent();
        DisableTestStartup(app);
        string root = Path.Combine(Path.GetTempPath(), "J5MovieOutput-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            string file = Path.Combine(root, "movie.json");
            File.WriteAllText(file, """{"sequences":["one.json","two.json","three.json"]}""");
            var movie = MovieDocument.Load(file);
            Check(MovieHardwareRouting.Effective(MovieHardwareRouting.For(movie, 0), movie.HardwareOutputDefault) == MovieHardwareOutput.UrdfOnly,
                "Older movie blocks default to URDF Only.");
            movie.HardwareOutputDefault = MovieHardwareOutput.HardwareAndUrdf;
            movie.SequenceHardwareOutputs = [MovieHardwareOutput.HardwareAndUrdf, MovieHardwareOutput.UrdfOnly, MovieHardwareOutput.UseMovieDefault];
            movie.Save(file);
            movie = MovieDocument.Load(file);
            var expected = new[] { MovieHardwareOutput.HardwareAndUrdf, MovieHardwareOutput.UrdfOnly, MovieHardwareOutput.HardwareAndUrdf };
            Check(Enumerable.Range(0, 3).Select(index => MovieHardwareRouting.Effective(MovieHardwareRouting.For(movie, index), movie.HardwareOutputDefault))
                .SequenceEqual(expected), "Saved movies preserve explicit overrides and use the saved default for inherited blocks.");
            Check(MovieHardwareRouting.Effective((MovieHardwareOutput)99, movie.HardwareOutputDefault) == MovieHardwareOutput.UrdfOnly,
                "An unrecognized block setting cannot enable physical hardware.");

            string sequence = Path.Combine(root, "one.json");
            File.WriteAllText(sequence, "{}");
            new EditorRecoverySnapshot
            {
                MovieHardwareDefault = movie.HardwareOutputDefault,
                MovieItems = [new() { FilePath = sequence, HardwareOutput = MovieHardwareOutput.UrdfOnly }]
            }.Save(root);
            var recovery = EditorRecoverySnapshot.Load(root);
            Check(recovery.MovieHardwareDefault == MovieHardwareOutput.HardwareAndUrdf &&
                recovery.MovieItems.Single().HardwareOutput == MovieHardwareOutput.UrdfOnly,
                "Recovery preserves the movie default and block override.");

            const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
            var window = new MainWindow();
            Type windowType = typeof(MainWindow);
            var items = (List<MovieSequenceItem>)windowType.GetField("_movieItems", flags).GetValue(window);
            for (int i = 0; i < 3; i++) items.Add(new() { FilePath = Path.Combine(root, movie.Sequences[i]), HardwareOutput = MovieHardwareRouting.For(movie, i) });
            windowType.GetField("_movieHardwareDefault", flags).SetValue(window, movie.HardwareOutputDefault);
            bool Permits(string method, bool physical) => (bool)windowType.GetMethod(method, flags).Invoke(window, new object[] { physical });
            var suppress = windowType.GetMethod("SetMovieHardwareSuppressed", flags);
            var drive = windowType.GetProperty("DriveHardwareAllowed", flags);
            var usesHardware = windowType.GetMethod("MovieCueUsesHardware", flags);
            Check((bool)usesHardware.Invoke(window, new object[] { 0 }) && !(bool)usesHardware.Invoke(window, new object[] { 1 }) &&
                (bool)usesHardware.Invoke(window, new object[] { 2 }), "The editor resolves physical, virtual, and return cues independently.");
            Check(!(bool)drive.GetValue(window), "A hardware-enabled cue never arms Drive HW.");
            suppress.Invoke(window, new object[] { true });
            Check(!Permits("PlaybackOutputAllowed", true) && !Permits("ControllerOutputAllowed", true) && Permits("PlaybackOutputAllowed", false),
                "The URDF-only gate blocks physical playback and live inputs while preserving virtual playback.");
            suppress.Invoke(window, new object[] { false });
            Check(!(bool)drive.GetValue(window), "Returning to a physical cue still requires Drive HW armed.");

            windowType.GetField("_moviePlaybackActive", flags).SetValue(window, true);
            windowType.GetField("_moviePlaybackIndex", flags).SetValue(window, 1);
            suppress.Invoke(window, new object[] { true });
            var stop = windowType.GetMethod("StopPlayback", flags);
            stop.Invoke(window, new object[] { false });
            Check(!Permits("PlaybackOutputAllowed", true), "A completed virtual cue keeps hardware suppressed while waiting for the next cue.");
            stop.Invoke(window, new object[] { true });
            Check(!(bool)windowType.GetField("_movieHardwareSuppressed", flags).GetValue(window),
                "An explicit stop releases the movie gate without arming Drive HW.");

            var timeline = new MovieTimelineView();
            timeline.SetItems(new List<MovieSequenceItem>
            {
                new() { FilePath = "Transfer to 3D.json", DurationSeconds = 12, Trigger = "Ctrl+6", Description = "Johnny appears on the virtual stage." },
                new() { FilePath = "Physical conversation.json", DurationSeconds = 18.4, Trigger = "Ctrl+5", Description = "Johnny looks toward the camera.",
                    HardwareOutput = MovieHardwareOutput.HardwareAndUrdf }
            });
            timeline.SelectedIndex = 1;
            string output = PreviewDirectory("movie-hardware-output");
            Directory.CreateDirectory(output);
            RenderControl(timeline, Path.Combine(output, "MovieOutput.png"), 640, 74);
            Check(timeline.ActualHeight == 74 && timeline.ActualWidth == 640, "Output icons render inside the existing timeline height.");
        }
        finally
        {
            app.Shutdown();
            Directory.Delete(root, recursive: true);
        }
    }
}
