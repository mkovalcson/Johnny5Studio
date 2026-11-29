using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
namespace ServoAnimator;
public partial class MainWindow
{
    private void CheckSequenceSetup(Action<bool,string> check,string report)
    {
        string root=ConfigRoot,model=Path.Combine(root,"robot.urdf");
        var baseline=new BackdropCommand {Framing=new UrdfFraming{HorizontalPercent=12},Background=new(){BackgroundMode=UrdfBackgroundMode.Urdf3D,
            Stage=new(){ModelFile=model,RobotX=4,RobotY=5,HeadingDegrees=30,ViewPanX=2,Props=new(){new(model,8,0)}}}};
        var incoming=new BackdropCommand {Framing=new UrdfFraming{HorizontalPercent=45},Background=new(){BackgroundMode=UrdfBackgroundMode.Color,BackgroundColor="#4488AA",
            Stage=new(){ModelFile=model,RobotX=20,RobotY=30,HeadingDegrees=90,ViewPanX=8,Props=new(){new(model,99,0)}}}};
        var only=SceneSettings.Merge(baseline,incoming,new());
        check(only.Background.BackgroundMode==UrdfBackgroundMode.Color && only.Framing.HorizontalPercent==12 && only.Background.Stage.RobotX==4 &&
            only.Background.Stage.ViewPanX==2 && only.Background.Stage.Props.Single().X==8,"Background-only scene application preserves robot placement, camera and placed props.");
        var all=SceneSettings.Merge(baseline,incoming,SceneApplyOptions.Full);
        check(all.Framing.HorizontalPercent==45 && all.Background.Stage.RobotX==20 && all.Background.Stage.Props.Single().X==99,
            "Full scene setup applies the selected camera, placement and props components.");
        check(baseline.Background.Stage.RobotX==4 && baseline.Framing.HorizontalPercent==12,"Applying a scene preset does not mutate its source or starting setup.");
        var cameraOnly=SceneSettings.Merge(baseline,incoming,new(){Background=false,Camera=true});
        check(cameraOnly.Background.BackgroundMode==UrdfBackgroundMode.Urdf3D && cameraOnly.Background.Stage.RobotX==4 && cameraOnly.Framing.HorizontalPercent==45,
            "Camera-only scene application leaves the background and robot placement intact.");
        var oldBackground=new ServoCommand {Servo=ServoNames.URDFBackground,OffsetSeconds=1,TextValue=incoming.ToJson()};
        var oldTimeline=new SceneTimelineResolver(baseline,new[]{oldBackground},root);
        check(oldTimeline.At(2).Settings.Background.Stage.Props.Single().X==99,
            "Legacy background cues that explicitly placed props retain those props, including the Function Test whiteboard.");
        incoming.Apply=new SceneApplyOptions();
        var newTimeline=new SceneTimelineResolver(baseline,new[]{new ServoCommand {Servo=ServoNames.URDFBackground,OffsetSeconds=1,TextValue=incoming.ToJson()}},root);
        check(newTimeline.At(2).Settings.Background.Stage.Props.Single().X==8,
            "New background-only cues preserve existing props even when the source contains other placements.");
        incoming.Apply=null;
        string legacy=Path.Combine(root,"legacy-scene.json");
        var legacyScene=new BackgroundLibraryItem{Name="Legacy scene",RobotModelFile="missing-old-robot.urdf",Settings=new(){Framing=new(){HorizontalPercent=23},Background=new(){BackgroundMode=UrdfBackgroundMode.Color,BackgroundColor="#00FF00"}}};
        File.WriteAllText(legacy,JsonSerializer.Serialize(legacyScene));
        check(SavedSceneCommand.Read(root,legacy).Name=="Legacy scene","An existing scene remains usable even if its obsolete robot model is unavailable.");
        var saved=new BackgroundLibraryItem{Name="New staging preset",RobotModelFile=model,Settings=baseline};BackgroundLibrary.Save(root,saved,true);
        check(string.IsNullOrEmpty(BackgroundLibrary.Read(root,saved.FileName).RobotModelFile),"New scene presets store staging without a robot model.");
        var selection=new BackdropCommand{SceneFile=legacy,Apply=new(){Background=true}};
        check(BackdropCommand.Read(selection.ToJson()).Apply is {Background:true,Camera:false,Placement:false,Props:false},"Scene component choices survive command serialization.");
        ApiUrdfView.InstallModel(model,UrdfScene.Load(model),baseline.Framing);
        _doc=new AnimationDocument();_backdropDocument=null;
        check(StartingSequenceSetup().Framing.HorizontalPercent==12,
            "Changing only the starting background preserves the existing camera when no sequence camera was saved.");
        _doc=new AnimationDocument{UrdfSequenceSetup=new(){Framing=baseline.Framing.Clone(),Background=new(){BackgroundMode=UrdfBackgroundMode.Color,BackgroundColor="#0000FF"}},Commands=new(){
            new(){Servo=ServoNames.LoadBackdrop,OffsetSeconds=10,TextValue=new BackdropCommand{SceneFile=legacy}.ToJson()},
            new(){Servo=ServoNames.URDFBackground,OffsetSeconds=20,TextValue=new BackdropCommand{Background=new(){BackgroundMode=UrdfBackgroundMode.Color,BackgroundColor="#FF0000"}}.ToJson()},
            new(){Servo=ServoNames.LoadBackdrop,OffsetSeconds=30,TextValue=new BackdropCommand{SceneFile=legacy,Apply=new(){Background=false,Camera=true}}.ToJson()}
        }};
        var robot=ApiUrdfView.CurrentModelScene;
        foreach(var sample in new[]{(5d,"#0000FF",12d),(15d,"#00FF00",23d),(25d,"#FF0000",23d),(35d,"#FF0000",23d),(5d,"#0000FF",12d),(25d,"#FF0000",23d)})
        {
            _cursorTime=sample.Item1;ApplyBackdropTimeline();
            check(ApiUrdfView.CaptureBackground().BackgroundColor==sample.Item2 && Math.Abs(ApiUrdfView.CaptureCurrentFraming().HorizontalPercent-sample.Item3)<.001 && ReferenceEquals(robot,ApiUrdfView.CurrentModelScene),
                $"Sequence defaults and timeline scene components resolve at {sample.Item1} seconds without replacing the robot.");
        }
        _cursorTime=25;
        SetSequenceStartingSetup(new(){Framing=baseline.Framing.Clone(),Background=new(){BackgroundMode=UrdfBackgroundMode.Color,BackgroundColor="#AABBCC"}});
        check(ApiUrdfView.CaptureBackground().BackgroundColor=="#FF0000","Changing the starting background does not override a later timeline background cue.");
        _cursorTime=5;ApplyBackdropTimeline();check(ApiUrdfView.CaptureBackground().BackgroundColor=="#AABBCC","Seeking before all cues restores the new sequence starting background.");
        UndoSteps(1);check(_doc.UrdfSequenceSetup.Background.BackgroundColor=="#0000FF","Undo restores the sequence's starting settings as one action.");
        Redo_Executed(this,null);check(_doc.UrdfSequenceSetup.Background.BackgroundColor=="#AABBCC","Redo restores the sequence's starting settings.");
        string image=Path.Combine(root,"Backdrops","test.png");Directory.CreateDirectory(Path.GetDirectoryName(image));
        var bitmap=BitmapSource.Create(1,1,96,96,PixelFormats.Bgra32,null,new byte[]{0,0,255,255},4);var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(bitmap));using(var file=File.Create(image))encoder.Save(file);
        _doc.UrdfSequenceSetup=new(){Framing=baseline.Framing.Clone(),Background=new(){BackgroundMode=UrdfBackgroundMode.Image,BackgroundImage="Backdrops/test.png"}};
        string sequence=Path.Combine(root,"sequence-starting-settings.json");_doc.Save(sequence);var loaded=AnimationDocument.Load(sequence);
        check(loaded.UrdfSequenceSetup.Background.BackgroundMode==UrdfBackgroundMode.Image && loaded.UrdfSequenceSetup.Background.BackgroundImage=="Backdrops/test.png",
            "The sequence saves and reloads its background type and matching 2D image selection.");
        RefreshSequenceAssetPickers();
        check(SequenceBackgroundTypePicker.SelectedIndex==2 && SequenceBackgroundPicker.Visibility==Visibility.Visible,
            "Sequence controls show the matching 2D backdrop selector for a saved image default.");
        string package=Path.Combine(root,"starting-settings.zip");
        ProjectPackage.Export(root,sequence,package,ProjectPackageKind.Sequence);
        using(var zip=System.IO.Compression.ZipFile.OpenRead(package))
            check(zip.Entries.Any(e=>e.FullName.EndsWith("test.png")),"Sequence packages include the starting 2D backdrop image.");
        var cloned=loaded.Clone();cloned.UrdfSequenceSetup.Framing.HorizontalPercent=99;
        check(loaded.UrdfSequenceSetup.Framing.HorizontalPercent==12,"Sequence clones keep independent starting camera and background settings.");
        var preset=new BackgroundLibraryItem{Name="Pure background",RobotModelFile=model,Settings=baseline};BackgroundLibrary.Save(root,preset);
        check(preset.Settings.Framing==null && preset.Settings.Background.Stage.Props==null && string.IsNullOrEmpty(preset.RobotModelFile),
            "Background presets exclude the robot model, camera snapshot and placed props.");
        using(ShowRobotModelLoading(model))check(MovieStatusText.Text.StartsWith("Loading robot model:"),"The bottom status bar shows when a robot model is loading.");
        check(!MovieStatusText.Text.StartsWith("Loading robot model:"),"The status bar clears the loading state after installation finishes.");
        var dialog=new SequenceSetupWindow(root,baseline,"");
        var choose=new SceneApplyOptionsWindow("Legacy scene");
        check(((System.Windows.Controls.StackPanel)((System.Windows.Controls.ScrollViewer)dialog.Content).Content).Children.OfType<System.Windows.Controls.ComboBox>().Single().SelectedItem.ToString()=="Use editor model",
            "The sequence model picker shows only the selected model name.");
        foreach(var window in new Window[]{dialog,choose})
        {
            var content=(FrameworkElement)window.Content;
            content.Measure(new Size(680,800));content.Arrange(new Rect(0,0,680,800));content.UpdateLayout();
            var preview=new RenderTargetBitmap(680,800,96,96,PixelFormats.Pbgra32);preview.Render(content);
            var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(preview));using var file=File.Create(Path.Combine(Path.GetDirectoryName(report),window==dialog?"sequence-setup-dialog.png":"scene-components-dialog.png"));png.Save(file);
        }
        check(dialog.Title=="Sequence Setup"&&choose.Title=="Apply Scene Preset","The unified sequence setup and scene-component dialogs construct successfully.");
        _cursorTime=0;_doc=new AnimationDocument();ApplyBackdropTimeline();
    }
}
