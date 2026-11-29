using System.Numerics;
using System.Text.Json;
namespace Johnny5VR;
internal static partial class VrTimelinePropChecks
{
    internal static void PreviewSequence(string config,string file,string folder)
    {
        Directory.CreateDirectory(folder);
        var show=PlaybackLibrary.Load(config,new(file,Path.GetFileNameWithoutExtension(file),false,""));var sequence=show.Sequences.Single();
        var settings=new ViewerSettings{ConfigFolder=config};
        var chosen=PlaybackLibrary.Scene(config,sequence.SceneReference,settings.Robot,settings.Backdrop,sequence.RobotModelReference,sequence.SceneryModelReference,sequence.StartingSetup);
        settings.AuthoredPropPlacement=sequence.PropCues.Length>0;settings.Robot=chosen.Robot;settings.Backdrop=chosen.Backdrop;settings.PlaybackStage=chosen.Stage;
        var scene=new UrdfReader().Load(settings);var rig=scene.Rig!;using var player=new PlaybackPlayer();player.Load(show);
        var path=new SecondaryMotionPath(sequence,player.PoseAt(0),rig.CasterRadius,rig.CasterTrail);
        var props=new VrPropPlayback(config,sequence,scene,settings.PlaybackStage,player.PoseAt,player.Epoch);
        ApplicationConfiguration.Initialize();using var host=new Form{Width=1280,Height=800,ShowInTaskbar=false};using var renderer=new Renderer(host.Handle,1280,800);
        renderer.Upload(scene);renderer.PrepareTimelineProps(props);
        var results=new List<object>();
        foreach(double time in new[]{180d,211,214,230,250,260})
        {
            rig.SetEffects(sequence.Effects,time);rig.Apply(player.PoseAt(time),path.At(time));renderer.UpdatePose(rig.Palette);
            var frame=props.Update(time,rig,double.PositiveInfinity);renderer.UpdateTimelineProps(frame);
            var board=frame.Props.First(p=>p.Asset.Boxes.Count>0);
            var bounds=board.Asset.Bounds;var center=Vector3.Transform(new((float)(bounds.X+bounds.SizeX/2),(float)(bounds.Y+bounds.SizeY/2),(float)(bounds.Z+bounds.SizeZ/2)),board.World);
            var normal=Vector3.Normalize(Vector3.TransformNormal(Vector3.UnitX,board.World));
            var right=Vector3.Normalize(Vector3.TransformNormal(Vector3.UnitY,board.World));
            var eye=center+normal*3+right*1.6f+Vector3.UnitY*.2f;
            renderer.Render(null,Matrix4x4.CreateLookAt(eye,center,Vector3.UnitY),eye);renderer.Screenshot(Path.Combine(folder,$"props-{time:0}.png"));
            var h=VrPropMath.Native(rig.PropHand(ServoAnimator.UrdfPropAnchor.RightHand,scene.PropsPlacement));
            var info=new{time,anchor=new[]{scene.RobotAnchor.X,scene.RobotAnchor.Y,scene.RobotAnchor.Z},hand=new[]{h.M11,h.M12,h.M13,h.M21,h.M22,h.M23,h.M31,h.M32,h.M33,h.M41,h.M42,h.M43},props=frame.Props.Select(p=>new{p.Id,position=new[]{p.World.M41,p.World.M42,p.World.M43}}).ToArray(),strokes=frame.Ink.Count,inkPoints=frame.Ink.Sum(s=>s.Points.Count),inkVertices=renderer.TimelineInkVertexCount};results.Add(info);Console.WriteLine(JsonSerializer.Serialize(info));
        }
        File.WriteAllText(Path.Combine(folder,"sequence-props.json"),JsonSerializer.Serialize(results,new JsonSerializerOptions{WriteIndented=true}));
        if(results.Count!=6||sequence.PropCues.Length==0)throw new InvalidOperationException("Sequence preview did not evaluate prop cues.");
    }
}
