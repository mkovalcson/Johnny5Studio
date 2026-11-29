using System.IO;
using System.Windows.Media.Media3D;

namespace ServoAnimator;

public partial class MainWindow
{
    private void CheckPropTimeline(Action<bool,string> check)
    {
        string root=Path.Combine(Path.GetTempPath(),"J5TimelineProps-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(root);
        UrdfPropLibrary.EnsureBuiltIns(root);
        var prop=UrdfPropPlacement.FromLibrary(root,UrdfPropLibrary.RemoteFile);
        string whiteboard=Path.Combine(root,"LibraryProps","MobileWhiteboard","model.urdf");Directory.CreateDirectory(Path.GetDirectoryName(whiteboard));
        File.WriteAllText(whiteboard,"<robot name='Whiteboard'><link name='board'><visual><origin xyz='0 0 2'/><geometry><box size='.1 1 1'/></geometry></visual></link></robot>");
        var standing=UrdfPropPlacement.FromLibrary(root,"LibraryProps/MobileWhiteboard/model.urdf") with {X=2,Y=3,Height=9,Scale=2,Pitch=12};
        var stage=new UrdfStageSettings{Props=[standing]};var models=UrdfStagePropModels.Build(stage,root);
        check(standing.PlacementType==UrdfPropPlacementType.FloorStanding&&standing.KeepOnFloor==true&&Math.Abs(models.Bounds.Z)<1e-7,
            "Whiteboards default to floor standing and contact the floor after scale and rotation despite an offset model origin.");
        new UrdfPropDefaults{PlacementType=UrdfPropPlacementType.FixedScenery,KeepOnFloor=false}.Save(root,prop.ModelFile);
        check(UrdfPropDefaults.Read(root,prop.ModelFile).PlacementType==UrdfPropPlacementType.FixedScenery,"Library placement defaults survive save/load.");
        Matrix3D Place(UrdfPropPlacement p)=>UrdfStagePropModels.Placement(p).Value;
        Matrix3D Hand(double t,UrdfPropAnchor hand)
        {var m=Matrix3D.Identity;m.Rotate(new Quaternion(new Vector3D(0,0,1),t*10));m.Translate(new(t,hand==UrdfPropAnchor.LeftHand?-1:1,2));return m;}
        ServoCommand Cue(double t,UrdfPropAction action,UrdfPropPlacement placement=null,bool keep=true,UrdfPropAnchor anchor=UrdfPropAnchor.Scene,double duration=0)=>new()
        {Servo=ServoNames.URDFProp,OffsetSeconds=t,TextValue=new UrdfPropCommand{Props=[new(){Id="Remote 1",Action=action,Anchor=anchor,Placement=placement??prop,KeepWorldPosition=keep,TransitionSeconds=duration}]}.ToJson()};
        var commands=new[]{Cue(0,UrdfPropAction.Place,prop with {X=1}),Cue(2,UrdfPropAction.Attach,anchor:UrdfPropAnchor.RightHand),Cue(5,UrdfPropAction.Release),Cue(7,UrdfPropAction.Hide),Cue(9,UrdfPropAction.Show)};
        var timeline=new UrdfPropTimeline(commands);
        var atPickup=timeline.At(2,Hand,Place).Single().Transform;
        check(Math.Abs(atPickup.OffsetX-1)<1e-8&&Math.Abs(atPickup.OffsetY)<1e-8,"Keep-position pickup does not jump to the hand anchor.");
        var expected=Place(prop with {X=1});var inverse=Hand(2,UrdfPropAnchor.RightHand);inverse.Invert();expected.Append(inverse);expected.Append(Hand(4,UrdfPropAnchor.RightHand));
        check(Near(timeline.At(4,Hand,Place).Single().Transform,expected),"A held prop follows both hand translation and wrist rotation.");
        var release=timeline.At(5,Hand,Place).Single().Transform;
        check(Near(release,timeline.At(6,Hand,Place).Single().Transform),"Release freezes the prop at the hand pose at the release time.");
        check(timeline.At(8,Hand,Place).Count==0&&Near(timeline.At(10,Hand,Place).Single().Transform,release),"Hide/show preserves the released prop transform.");
        foreach(double t in new[]{6d,1d,4d,10d,3d,6d})
            check(timeline.At(t,Hand,Place).SequenceEqual(new UrdfPropTimeline(commands).At(t,Hand,Place)),$"Prop state at {t} seconds is independent of seek history.");
        var move=new UrdfPropTimeline(new[]{Cue(0,UrdfPropAction.Place),Cue(2,UrdfPropAction.Place,prop with {X=2,Yaw=90},duration:2)});
        var halfway=move.At(3,Hand,Place).Single().Transform;
        check(Math.Abs(halfway.OffsetX-1)<1e-8&&Math.Abs(halfway.M11-Math.Sqrt(.5))<1e-8,"Timed prop movement interpolates translation and rotation.");
        var gripCue=Cue(2,UrdfPropAction.Attach,prop with {X=.03,Height=.04},false,UrdfPropAnchor.LeftHand);
        var gripTrack=new UrdfPropTimeline(new[]{Cue(0,UrdfPropAction.Place),gripCue});
        var gripExpected=Place(prop with {X=.03,Height=.04});gripExpected.Append(Hand(3,UrdfPropAnchor.LeftHand));
        check(Near(gripTrack.At(3,Hand,Place).Single().Transform,gripExpected),"A saved grip alignment is relative to the selected palm.");
        var both=new UrdfPropCommand{Props=[new(){Id="A",Placement=prop},new(){Id="B",Placement=prop with {X=1}}]};
        var disabled=Cue(1,UrdfPropAction.Hide);disabled.Disable=true;
        check(new UrdfPropTimeline(new[]{new ServoCommand{Servo=ServoNames.URDFProp,TextValue=both.ToJson()},disabled}).At(2,Hand,Place).Count==2,"Multiple instances share a timeline point and disabled prop cues are ignored.");
        bool invalid=false;try{UrdfPropCommand.Read("{\"Props\":[{\"Id\":\"A\"},{\"Id\":\"a\"}]}");}catch(InvalidDataException){invalid=true;}
        check(invalid,"Ambiguous duplicate prop names are rejected.");
        var document=new AnimationDocument{Commands=commands.ToList()};string sequence=Path.Combine(root,"sequence.json");document.Save(sequence);
        check(AnimationDocument.Load(sequence).Commands.All(c=>c.Servo==ServoNames.URDFProp)&&ServoCommand.IsUrdfOnly(ServoNames.URDFProp)&&ServoCommand.IsTextValued(ServoNames.URDFProp),"Prop commands survive sequence serialization as URDF-only text commands.");
        var original=Place(prop with {X=.03,Y=-.01,Height=.07,Yaw=24,Pitch=37,Roll=-16,Scale=2});
        check(Near(original,Place(UrdfPropTimeline.PlacementFromMatrix(prop,original))),"Grip orientation converts to editable position and angles without changing the transform.");

        // Tiny articulated model exercises the actual renderer's full wrist/arm transform chain.
        string robot=Path.Combine(root,"robot.urdf");
        File.WriteAllText(robot,"""
        <robot name="Hand test">
          <link name="head_link"><visual><origin xyz="0 0 .4"/><geometry><box size=".08 .08 .08"/></geometry></visual></link>
          <link name="wrist"/><link name="body_seg_hand_right_link"><visual><geometry><box size=".045 .055 .025"/></geometry></visual></link>
          <joint name="WristRollRight" type="revolute"><parent link="head_link"/><child link="wrist"/><origin xyz="0 .15 .4"/><axis xyz="0 0 1"/><limit lower="-3.14" upper="3.14" effort="1" velocity="1"/></joint>
          <joint name="WristPitchRight" type="revolute"><parent link="wrist"/><child link="body_seg_hand_right_link"/><axis xyz="0 1 0"/><limit lower="-1" upper="1" effort="1" velocity="1"/></joint>
        </robot>
        """);
        var view=ApiUrdfView;view.PresentationRootOverride=root;view.InstallModel(robot,UrdfScene.Load(robot),new UrdfFraming());
        var config=UrdfConfiguration.CreateDefault(robot);config.Presentation.BackgroundMode=UrdfBackgroundMode.Color;config.Presentation.BackgroundColor="#334155";
        view.SetUrdfConfiguration(config);view.SetTimelineBackground(config.Presentation);
        view.ApplyBodyControl(ServoNames.B_WristPitchRight,0);view.ApplyBodyControl(ServoNames.B_WristRollRight,0);
        var before=view.PropHandTransform(UrdfPropAnchor.RightHand);view.ApplyBodyControl(ServoNames.B_WristPitchRight,80);view.ApplyBodyControl(ServoNames.B_WristRollRight,30);
        check(!Near(before,view.PropHandTransform(UrdfPropAnchor.RightHand)),"Palm attachment includes both wrist pitch and wrist roll in the rendered model.");
        var floorMatrix=view.PropFloorTransform(standing,Place(standing));
        check(Math.Abs(new MatrixTransform3D(floorMatrix).TransformBounds(UrdfScene.Load(whiteboard).RootModel.Bounds).Z)<1e-7,"Released floor props snap their transformed geometry to the floor.");
        _folders=new FolderSettings{ConfigFolder=root};new UrdfModelSettings{ModelFile=robot}.Save(root);_urdfConfig.CopyFrom(config);
        _doc=new AnimationDocument{Commands=commands.Concat(new[]{
            new ServoCommand{Servo=ServoNames.B_WristPitchRight,OffsetSeconds=0,NumericValue=0},
            new ServoCommand{Servo=ServoNames.B_WristPitchRight,OffsetSeconds=3,NumericValue=50},
            new ServoCommand{Servo=ServoNames.B_WristPitchRight,OffsetSeconds=5,NumericValue=100},
            new ServoCommand{Servo=ServoNames.B_WristPitchRight,OffsetSeconds=6,NumericValue=-100}}).ToList()};
        RebuildPlaybackIndexes();RefreshMarkers();_cursorTime=6;UpdateServoState(6);
        var jumped=view.PropRenderedTransform("Remote 1");check(jumped.HasValue,"Timeline playback installs a prop instance in the rendered scene.");
        foreach(double stamp in new[]{1d,2d,4d,5d,6d}){_cursorTime=stamp;UpdateServoState(stamp);}
        check(Near(jumped.Value,view.PropRenderedTransform("Remote 1").Value),"The real editor produces the same released pose when seeking directly or playing through pickup.");
        var priorPlayback=_propPlayback[view];RebuildSplineData();_cursorTime=6;UpdateServoState(6);
        check(ReferenceEquals(priorPlayback,_propPlayback[view]),"Restarting unchanged playback retains the prepared prop and ink history.");
        _doc.Commands.Add(new(){Servo=ServoNames.URDFBackground,OffsetSeconds=5.5,TextValue=new BackdropCommand{Background=new(){BackgroundMode=UrdfBackgroundMode.Color,BackgroundColor="#112233"}}.ToJson()});
        RebuildPlaybackIndexes();RefreshMarkers();_cursorTime=6;UpdateServoState(6);
        check(Near(jumped.Value,view.PropRenderedTransform("Remote 1").Value),"A background change preserves the released prop and its historical hand pose.");
        view.ApplyPropFrames(new[]{new UrdfPropFrame("Colored prop",prop with {Color="#1E50C8"},Matrix3D.Identity)});
        check(!view.HasTvScreen("missing_screen"),"Colored timeline props retain a real model path during TV lookup and API state reads.");
        view.ResetTimelineProps();
        var formCommand=new UrdfPropCommand{Props=[new(){Id="Remote 1",Action=UrdfPropAction.Attach,Anchor=UrdfPropAnchor.RightHand,KeepWorldPosition=false,Placement=prop with {Height=.025}}]};
        var form=new UrdfPropEditorWindow(formCommand,root,view,Array.Empty<ServoCommand>(),0);
        string image=Path.Combine(Path.GetTempPath(),"J5-Prop-Editor-Preview.png");form.CaptureCheckImage(image);
        check(File.Exists(image)&&new FileInfo(image).Length>10000,"The live prop editor opens and renders its placement and grip controls.");
        view.ApplyPropFrames(Array.Empty<UrdfPropFrame>());
        CheckPropParents(check,root,view,standing,prop);
    }
    private static bool Near(Matrix3D a,Matrix3D b)=>
        new[]{a.M11-b.M11,a.M12-b.M12,a.M13-b.M13,a.M21-b.M21,a.M22-b.M22,a.M23-b.M23,a.M31-b.M31,a.M32-b.M32,a.M33-b.M33,a.OffsetX-b.OffsetX,a.OffsetY-b.OffsetY,a.OffsetZ-b.OffsetZ}.All(v=>Math.Abs(v)<1e-7);
}
