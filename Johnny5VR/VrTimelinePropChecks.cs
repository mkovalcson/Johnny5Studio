using System.Numerics;
using System.Text.Json;
using ServoAnimator;

namespace Johnny5VR;
internal static partial class VrTimelinePropChecks
{
    internal static void Run(string? output=null)
    {
        string root=Directory.CreateTempSubdirectory("J5VrTimelineProps-").FullName;int count=0;
        void Check(bool okay,string message){if(!okay)throw new InvalidOperationException(message);count++;Console.WriteLine("PASS: "+message);}
        try
        {
            File.WriteAllText(Path.Combine(root,"robot.urdf"),"""
                <robot name="Prop rig"><link name="head_link"><visual name="body_fixture"><origin xyz="0 0 .5"/><geometry><box size=".1 .1 1"/></geometry></visual></link>
                <link name="wrist"/><link name="body_seg_hand_right_link"><visual><geometry><box size=".05 .08 .03"/></geometry></visual></link>
                <joint name="WristRollRight" type="revolute"><parent link="head_link"/><child link="wrist"/><origin xyz=".2 0 .7"/><axis xyz="0 0 1"/><limit lower="-3.14" upper="3.14"/></joint>
                <joint name="WristPitchRight" type="revolute"><parent link="wrist"/><child link="body_seg_hand_right_link"/><axis xyz="0 1 0"/><limit lower="-1" upper="1"/></joint></robot>
                """);
            File.WriteAllText(Path.Combine(root,"floor.urdf"),"<robot name='Floor'><link name='backdrop_floor_link'><visual name='backdrop_floor_visual'><origin xyz='0 0 -.1'/><geometry><box size='4 4 .2'/></geometry></visual></link></robot>");
            File.WriteAllText(Path.Combine(root,"board.urdf"),"<robot name='Board'><link name='board'><writing_surface/><visual><origin xyz='0 0 .5'/><geometry><box size='.01 .6 .5'/></geometry><material><color rgba='.95 .95 .95 1'/></material></visual></link></robot>");
            File.WriteAllText(Path.Combine(root,"marker.urdf"),"<robot name='Marker'><marker nib='0 0 0' radius='.001' default_color='#1E50C8'/><link name='marker'><visual><geometry><sphere radius='.003'/></geometry><material name='marker_ink'><color rgba='1 0 1 1'/></material></visual></link></robot>");
            var settings=new ViewerSettings{ConfigFolder=root,Robot="robot.urdf",Backdrop="floor.urdf",RobotHeightMetres=1,Distance=2};
            var scene=new UrdfReader().Load(settings);var rig=scene.Rig!;
            Check(Math.Abs(scene.RobotHeightMetres-1)<1e-6,"Standalone VR retains the one-metre URDF fixture at its authored size.");
            var legacy=System.Text.Json.JsonSerializer.Deserialize<ViewerSettings>("{\"Scale\":2,\"RobotHeightMetres\":3}")!;legacy.ConfigFolder=root;legacy.Robot="robot.urdf";legacy.Backdrop="floor.urdf";legacy.Distance=settings.Distance;
            Check(legacy.Scale==1&&new UrdfReader().Load(legacy).Opaque.SequenceEqual(scene.Opaque),"Legacy robot-height and scene-scale settings cannot resize a loaded URDF scene.");
            var board=new UrdfPropPlacement("board.urdf"){KeepOnFloor=false};
            var marker=new UrdfPropPlacement("marker.urdf"){X=.006,Y=-.1,Height=.5,KeepOnFloor=false,Color="#1E50C8"};
            (double,UrdfPropCue) Cue(double t,string id,UrdfPropAction action,UrdfPropPlacement p,UrdfPropAnchor anchor=UrdfPropAnchor.Scene,string? parent=null,bool keep=true,double duration=0)
                =>(t,new(){Id=id,Action=action,Placement=p,Anchor=anchor,ParentId=parent,KeepWorldPosition=keep,TransitionSeconds=duration});
            var cues=new[]{Cue(0,"board",UrdfPropAction.Place,board),Cue(0,"marker",UrdfPropAction.Place,marker,UrdfPropAnchor.Prop,"board"),
                Cue(2,"marker",UrdfPropAction.Attach,marker,UrdfPropAnchor.RightHand),Cue(4,"marker",UrdfPropAction.Release,marker),Cue(5,"marker",UrdfPropAction.Hide,marker),Cue(6,"marker",UrdfPropAction.Show,marker)};
            var tracks=new[]{new MotionTrack("B_WristRollRight","",[new(0,0,false),new(3,80,false)],true),new MotionTrack("B_WristPitchRight","",[new(0,0,false),new(3,60,false)],true)};
            var sequence=new PlaybackSequence("props.json","Props",8,tracks,[],false,"",[]){PropCues=cues};
            Dictionary<string,(double Value,double Stamp,string Servo)> Pose(double time)=>tracks.ToDictionary(t=>"servo:"+t.Servo,t=>{var p=t.At(time)!.Value;return(p.Value,p.Stamp,t.Servo);});
            var playback=new VrPropPlayback(root,sequence,scene,null,Pose,1);
            var before=playback.FramesAt(1.999).Single(f=>f.Id=="marker");var attached=playback.FramesAt(2).Single(f=>f.Id=="marker");
            Check(Near(before.Transform,attached.Transform),"Keep-position pickup preserves the marker pose at attachment.");
            var at3=playback.FramesAt(3).Single(f=>f.Id=="marker");
            Check(!Near(attached.Transform,at3.Transform),"An attached marker follows both wrist rotation and pitch.");
            Check(playback.FramesAt(3).Count==2,"Picking up the marker leaves one marker instance and its whiteboard.");
            Check(Near(playback.FramesAt(4).Single(f=>f.Id=="marker").Transform,playback.FramesAt(4.9).Single(f=>f.Id=="marker").Transform),"Release holds the prop at the hand pose at release time.");
            Check(playback.FramesAt(5.5).Count==1&&playback.FramesAt(6.5).Count==2,"Hide and show preserve prop identity and released placement.");
            foreach(double time in new[]{3d,.5,6.5,2,4.5,3})Check(playback.FramesAt(time).SequenceEqual(new VrPropPlayback(root,sequence,scene,null,Pose,1).FramesAt(time)),"Prop state at "+time+" seconds is independent of seek history.");
            var parentSequence=sequence with{PropCues=[cues[1],cues[0],Cue(1,"board",UrdfPropAction.Place,board with{Y=.3,Yaw=30})]};
            var parents=new VrPropPlayback(root,parentSequence,scene,null,Pose,1);
            var parentFrame=parents.FramesAt(2);var expected=UrdfPropTimeline.LocalPlacement(marker);expected.Append(parentFrame.Single(f=>f.Id=="board").Transform);
            Check(Near(expected,parentFrame.Single(f=>f.Id=="marker").Transform),"The marker follows its board even when child and parent cues are serialized in reverse order.");
            var floorPlacement=board with{Height=20,KeepOnFloor=true,Pitch=20,Scale=1.4};
            var floorAsset=playback.Assets.Single(a=>a.File.EndsWith("board.urdf"));
            Check(Math.Abs(new System.Windows.Media.Media3D.MatrixTransform3D(playback.Place(floorPlacement)).TransformBounds(floorAsset.Bounds).Z)<1e-6,"Floor-standing props rest on the floor after scale and rotation.");
            var drawing=sequence with{Tracks=[],PropCues=[cues[0],cues[1],Cue(1,"marker",UrdfPropAction.Place,marker with{Y=.15},UrdfPropAnchor.Prop,"board",duration:2)]};
            Dictionary<string,(double Value,double Stamp,string Servo)> Neutral(double time)=>new();
            var drawPlayback=new VrPropPlayback(root,drawing,scene,null,Neutral,1);rig.Apply(new());
            var drawn=drawPlayback.Update(3,rig,double.PositiveInfinity);
            Check(drawn.Ink.Sum(s=>s.Points.Count)>10,"A moving marker writes continuous ink on the board in standalone playback.");
            Check(drawn.Ink.All(s=>s.Color.R==30&&s.Color.G==80&&s.Color.B==200),"Marker color is used for the recorded ink.");
            var rewind=drawPlayback.Update(.2,rig,double.PositiveInfinity);
            Check(rewind.Ink.Sum(s=>s.Points.Count)<drawn.Ink.Sum(s=>s.Points.Count),"Seeking backward hides ink written later.");
            drawPlayback.Reset(Neutral,2);var loop=drawPlayback.Update(.2,rig,double.PositiveInfinity);
            Check(loop.Ink.Sum(s=>s.Points.Count)==rewind.Ink.Sum(s=>s.Points.Count)&&drawPlayback.Epoch==2,"Restarting or looping rebuilds ink from the sequence start.");
            var document=new AnimationDocument{Commands=cues.GroupBy(c=>c.Item1).Select(g=>new ServoCommand{Servo=ServoNames.URDFProp,OffsetSeconds=g.Key,TextValue=new UrdfPropCommand{Props=g.Select(c=>c.Item2).ToList()}.ToJson()}).ToList()};
            string file=Path.Combine(root,"props.json");document.Save(file);
            var loaded=PlaybackLibrary.Load(root,new("props.json","Props",false,""));
            Check(loaded.Sequences.Single().PropCues.Length==cues.Length&&!loaded.Warnings.Any(w=>w.Contains("URDFProp")),"The sequence reader accepts URDF Prop commands without unsupported-effect warnings.");
            ApplicationConfiguration.Initialize();using var form=new Form{Width=640,Height=480,ShowInTaskbar=false};
            using var renderer=new Renderer(form.Handle,640,480);renderer.Upload(scene);renderer.PrepareTimelineProps(drawPlayback);
            drawn=drawPlayback.Update(3,rig,double.PositiveInfinity);renderer.UpdateTimelineProps(drawn);
            int models=renderer.PropBufferAllocations,inkBuffers=renderer.InkBufferAllocations;
            for(int i=0;i<4;i++)renderer.UpdateTimelineProps(drawn);
            Check(renderer.TimelinePropCount==2&&renderer.PropBufferAllocations==models&&renderer.InkBufferAllocations==inkBuffers,"Repeated prop frames reuse GPU model and ink buffers.");
            Check(renderer.TimelineInkVertexCount>0,"The native VR rendering layer uploads visible whiteboard ink.");
            var eye=new Vector3(0,.6f,0);var view=Matrix4x4.CreateLookAt(eye,new(0,.5f,-2),Vector3.UnitY);
            renderer.Render(null,view,eye);
            if(output!=null)renderer.Screenshot(output);
            Check(renderer.TimelinePropCount==drawn.Props.Count,"The standalone desktop/VR scene draws the evaluated prop frame.");
            renderer.CheckNativeScale(Check);
            Console.WriteLine($"PASS: {count} standalone VR timeline prop checks (no headset required).");
        }
        finally
        {
            if(ConfigurationPaths.IsWithin(Path.GetTempPath(),root)&&Path.GetFileName(root).StartsWith("J5VrTimelineProps-",StringComparison.Ordinal))Directory.Delete(root,true);
        }
    }
    private static bool Near(System.Windows.Media.Media3D.Matrix3D a,System.Windows.Media.Media3D.Matrix3D b)
    {
        var x=VrPropMath.Native(a);var y=VrPropMath.Native(b);
        return Vector3.Distance(x.Translation,y.Translation)<1e-5f&&Math.Abs(x.M11-y.M11)+Math.Abs(x.M12-y.M12)+Math.Abs(x.M13-y.M13)+Math.Abs(x.M21-y.M21)+Math.Abs(x.M22-y.M22)+Math.Abs(x.M23-y.M23)+Math.Abs(x.M31-y.M31)+Math.Abs(x.M32-y.M32)+Math.Abs(x.M33-y.M33)<1e-4;
    }
}
