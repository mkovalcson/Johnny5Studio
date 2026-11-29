using System.IO;
using System.Windows.Media.Media3D;

namespace ServoAnimator;

public partial class MainWindow
{
    private void CheckBackgroundCommand(Action<bool, string> check)
    {
        string root = Path.Combine(Path.GetTempPath(), "J5BackgroundChecks-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        string model = Path.Combine(root, "robot.urdf");
        const string robot = """
            <robot name="test">
              <link name="head_link"><visual><geometry><box size=".02 .02 .02"/></geometry></visual></link>
              <link name="left"/>
              <link name="right"/>
              <joint name="ElbowLeft" type="revolute"><parent link="head_link"/><child link="left"/><axis xyz="0 0 1"/><limit lower="-1" upper="1.2" effort="1" velocity="1"/></joint>
              <joint name="ElbowRight" type="revolute"><parent link="head_link"/><child link="right"/><axis xyz="0 0 1"/><limit lower="-1" upper="1.2" effort="1" velocity="1"/></joint>
            </robot>
            """;
        File.WriteAllText(model, robot);
        string secondModel = Path.Combine(root, "second.urdf");
        File.WriteAllText(secondModel, robot);
        _folders = new FolderSettings { ConfigFolder = root };
        new UrdfModelSettings { ModelFile = model }.Save(root);
        var config = UrdfConfiguration.CreateDefault(model);
        config.Presentation.BackgroundMode = UrdfBackgroundMode.Color;
        config.Presentation.BackgroundColor = "#102030";
        _urdfConfig.CopyFrom(config);
        var view = ApiUrdfView;
        view.CancelStartupPreview();
        view.InstallModel(model, UrdfScene.Load(model), new UrdfFraming { HorizontalPercent = 12 });
        view.SetUrdfConfiguration(config);

        var pair = PairedBodyControls.Find(ServoNames.B_Elbow);
        var right = new ServoStateRow(ServoNames.B_ElbowRight) { Value = 100, Offset = 85.365 };
        var left = new ServoStateRow(ServoNames.B_ElbowLeft) { Value = 0 };
        var gang = new ServoStateRow(ServoNames.B_Elbow) { Value = 0 };
        view.ApplyBodyPose(new[] { gang, left, right });
        check(view.BodyPosition(ServoNames.B_ElbowRight) == 100,
            "A future untouched ganged elbow does not override the right elbow at 85 seconds.");
        view.CurrentModelScene.TryTransformLinkPoint("right", new Point3D(1, 0, 0), out var bent);
        check(Math.Abs(bent.Y - Math.Sin(1.2)) < .0001,
            "The individual elbow's 100 percent value bends the URDF joint.");
        gang.Offset = 91.345;
        gang.Value = 45;
        view.ApplyBodyPose(new[] { gang, left, right });
        var members = PairedBodyControls.Resolve(pair, config, 45);
        check(members.All(member => Math.Abs(view.BodyPosition(member.Servo) - member.Value) < .001),
            "A later ganged elbow controls both sides identically.");
        right.Offset = gang.Offset;
        right.Value = -50;
        view.ApplyBodyPose(new[] { right, left, gang });
        check(members.All(member => Math.Abs(view.BodyPosition(member.Servo) - member.Value) < .001),
            "A ganged elbow wins an overlapping command at the same time.");
        right.Offset = 95;
        right.Value = 100;
        view.ApplyBodyPose(new[] { gang, left, right });
        check(view.BodyPosition(ServoNames.B_ElbowRight) == 100 &&
            Math.Abs(view.BodyPosition(ServoNames.B_ElbowLeft) - members[0].Value) < .001,
            "An individual command after the gang takes over its own elbow.");

        string Preset(string color) => new BackdropCommand
        {
            Background = new UrdfPresentationSettings { BackgroundMode = UrdfBackgroundMode.Color, BackgroundColor = color }
        }.ToJson();
        var scene = new BackgroundLibraryItem
        {
            Name = "Scene", RobotModelFile = secondModel,
            Settings = new BackdropCommand
            {
                Background = new UrdfPresentationSettings { BackgroundMode = UrdfBackgroundMode.Color, BackgroundColor = "#00FF00" },
                Framing = new UrdfFraming { HorizontalPercent = 23 }
            }
        };
        BackgroundLibrary.Save(root, scene, scenes: true);
        _doc = new AnimationDocument
        {
            Commands = new()
            {
                new() { Servo = ServoNames.URDFBackground, OffsetSeconds = 10, TextValue = Preset("#FF0000") },
                new() { Servo = ServoNames.URDFBackground, OffsetSeconds = 20, TextValue = Preset("#0000FF") },
                new() { Servo = ServoNames.LoadBackdrop, OffsetSeconds = 30, TextValue = new BackdropCommand { SceneFile = scene.FileName }.ToJson() },
                new() { Servo = ServoNames.URDFBackground, OffsetSeconds = 40, TextValue = Preset("#FFFF00") },
                new() { Servo = ServoNames.URDFBackground, OffsetSeconds = 45, TextValue = Preset("#FF00FF"), Disable = true }
            }
        };
        check(ServoCommand.IsTextValued(ServoNames.URDFBackground) && ServoCommand.IsUrdfOnly(ServoNames.URDFBackground) &&
            CommandVM.ServoPickOptions.Any(option => option.Servo == ServoNames.URDFBackground),
            "URDFBackground is a selectable URDF-only text command.");
        var copyFile = Path.Combine(root, "sequence.json");
        _doc.Save(copyFile);
        check(AnimationDocument.Load(copyFile).Commands.Count(c => c.Servo == ServoNames.URDFBackground) == 4,
            "Background cues survive sequence save/load.");
        foreach (var sample in new[] { (25d, "#0000FF", model, 12d), (15d, "#FF0000", model, 12d),
            (5d, "#102030", model, 12d), (35d, "#00FF00", model, 23d),
            (50d, "#FFFF00", model, 23d), (35d, "#00FF00", model, 23d), (25d, "#0000FF", model, 12d) })
        {
            _cursorTime = sample.Item1;
            ApplyBackdropTimeline();
            check(view.CaptureBackground().BackgroundColor == sample.Item2 &&
                view.LoadedModelFile == sample.Item3 && Math.Abs(view.CaptureCurrentFraming().HorizontalPercent - sample.Item4) < .001,
                $"Background at {sample.Item1} seconds resolves correctly while preserving the scene's robot and framing.");
        }
        bool rejected = false;
        try { BackdropCommand.ReadBackground(new BackdropCommand { SceneFile = scene.FileName }.ToJson()); }
        catch (InvalidDataException) { rejected = true; }
        check(rejected, "URDFBackground rejects a scene-switching payload.");
        string originalCommands = System.Text.Json.JsonSerializer.Serialize(_doc.Commands);
        _doc.UrdfRobotModelFile = Path.GetFileName(model);
        foreach (double time in new[] { 5d, 35d, 50d, 15d })
        {
            _cursorTime = time; ApplyBackdropTimeline();
            check(view.LoadedModelFile == model, $"Sequence robot selection takes precedence over saved scenes at {time} seconds.");
        }
        _doc.UrdfRobotModelFile = ""; _cursorTime = 35; ApplyBackdropTimeline();
        check(view.LoadedModelFile == model, "Existing scene presets never override the editor robot model.");
        _cursorTime = 25; ApplyBackdropTimeline();
        SetSequenceAsset(Path.GetFileName(secondModel), true);
        check(view.LoadedModelFile == secondModel && view.CaptureBackground().BackgroundColor == "#0000FF" &&
            Math.Abs(view.CaptureCurrentFraming().HorizontalPercent - 12) < .001,
            "Changing only the sequence robot preserves background and camera framing.");
        UndoSteps(1);
        check(_doc.UrdfRobotModelFile == "" && view.LoadedModelFile == model, "Undo restores both the sequence robot choice and the visible robot.");
        Redo_Executed(this, null);
        check(view.LoadedModelFile == secondModel && _doc.UrdfRobotModelFile == Path.GetFileName(secondModel), "Redo restores the sequence robot choice.");
        var original = new BackdropCommand { Background = new UrdfPresentationSettings { Stage = new UrdfStageSettings
            { RobotX = 4, RobotY = 5, HeadingDegrees = 30, ViewPanX = 2,
              Props = new() { new UrdfPropPlacement(Path.GetFileName(model), 8, 0, 0, 0) } } },
            Framing = new UrdfFraming { HorizontalPercent = 19 } };
        _doc.UrdfSceneryModelFile = Path.GetFileName(model);
        var changed = SequenceBackgroundOverride(original, original.Framing);
        check(changed.Background.BackgroundMode == UrdfBackgroundMode.Urdf3D && changed.Background.Stage.ModelFile == model &&
            changed.Background.Stage.RobotX == 4 && changed.Background.Stage.RobotY == 5 && changed.Background.Stage.HeadingDegrees == 30 &&
            changed.Background.Stage.ViewPanX == 2 && changed.Background.Stage.Props.Single().X == 8 && changed.Framing.HorizontalPercent == 19,
            "Changing only URDF scenery retains robot placement, camera, props and stage adjustments.");
        check(original.Background.Stage.ModelFile != model, "Sequence scenery selection does not mutate the saved scene settings.");
        _cursorTime = 35; ApplyBackdropTimeline();
        check(view.CaptureBackground().BackgroundMode == UrdfBackgroundMode.Color && view.CaptureBackground().BackgroundColor=="#00FF00" && view.LoadedModelFile == secondModel, "Timeline scene backgrounds take over from the sequence starting scenery without changing its robot.");
        _doc.Save(copyFile); var loadedChoice = AnimationDocument.Load(copyFile);
        check(loadedChoice.UrdfRobotModelFile == Path.GetFileName(secondModel) && loadedChoice.UrdfSceneryModelFile == Path.GetFileName(model) &&
            loadedChoice.Clone().UrdfRobotModelFile == loadedChoice.UrdfRobotModelFile,
            "Both sequence choices survive save/load and cloning.");
        check(System.Text.Json.JsonSerializer.Serialize(_doc.Commands) == originalCommands &&
            UrdfModelSettings.Load(root).SelectedFile == model && BackgroundLibrary.Read(root, scene.FileName).RobotModelFile == "",
            "Sequence choices leave timeline commands and global model selection unchanged, while new presets omit robot models.");
        _doc.UrdfRobotModelFile = _doc.UrdfSceneryModelFile = ""; _cursorTime = 25; ApplyBackdropTimeline();
    }
}