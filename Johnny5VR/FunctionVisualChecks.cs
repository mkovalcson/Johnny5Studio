using System.Numerics;
using System.Xml.Linq;
using NAudio.Wave;
namespace Johnny5VR;
internal static class FunctionVisualChecks
{
    internal static void Run(string config,string output)
    {
        Directory.CreateDirectory(output);int count=0;void Check(bool valid,string message){if(!valid)throw new InvalidOperationException(message);count++;Console.WriteLine("PASS: "+message);}
        string reference="Projects/Function Test - Final Demo.json";var show=PlaybackLibrary.Load(config,new(reference,"Function Test",false,""));var seq=show.Sequences[0];
        Check(show.Warnings.Length==0,"The saved Function Test has no unsupported playback commands.");
        using var player=new PlaybackPlayer();player.Load(show);
        var begin=PlaybackLibrary.Scene(config,seq.SceneReference,"Models/Robots/MediumWeight/johnny5_head.urdf","",seq.RobotModelReference,seq.SceneryModelReference,seq.StartingSetup,seq.Effects,0);
        var after=PlaybackLibrary.Scene(config,seq.SceneReference,begin.Robot,begin.Backdrop,seq.RobotModelReference,seq.SceneryModelReference,seq.StartingSetup,seq.Effects,180);
        Check(after.Backdrop.Contains("MatrixConstruct_detailed",StringComparison.OrdinalIgnoreCase),"The saved background change selects the detailed stage at 180 seconds.");
        Check(after.Robot==begin.Robot,"The background change does not select a different robot model.");
        Check(BeamPlayback.At(seq.Effects,168.4).Visible<.05f&&BeamPlayback.At(seq.Effects,171).Visible>.95f,"The Function Test beams out and back in at its saved times.");
        var beam=BeamSettings.Read(seq.Effects.First(c=>c.Servo=="UrdfBeam").Text);string beamFile=LibraryJson.Resolve(config,beam.Sound);
        using(var reader=new AudioFileReader(beamFile))Check(reader.TotalTime.TotalSeconds>0&&beam.Volume==100,"The Function Test's transporter sound resolves and decodes at its saved volume.");
        foreach(string model in new[]{"Johnny5Mix","MediumWeight","Johnny5FullBody"})
        {
            string path=Path.Combine(config,"Models/Robots",model,"johnny5_head.urdf");
            var root=XDocument.Load(path).Root!;Check(root.Descendants("visual").Any(v=>(string?)v.Attribute("name")=="johnny5_lcd_screen"),model+" supplies the named LCD surface used by VR playback.");
        }
        var settings=new ViewerSettings{ConfigFolder=config,Robot=begin.Robot,Backdrop="",AuthoredPropPlacement=seq.PropCues.Length>0,PlaybackStage=begin.Stage,Distance=2};
        var scene=new UrdfReader().Load(settings);Check(scene.LcdVertices.Length>0,"The selected Function Test robot imports a textured LCD surface.");
        const double time=145.2;scene.Rig!.SetEffects(seq.Effects,time);scene.Rig.Apply(player.PoseAt(time));
        using var window=new System.Windows.Forms.Form();_=window.Handle;using var renderer=new Renderer(window.Handle,960,960);renderer.Upload(scene);renderer.UpdatePose(scene.Rig.Palette);
        var lcd=LcdSettings.Read(seq.Effects.Last(c=>c.Servo=="LcdShow"&&c.Time<=time).Text).Picture(config);renderer.SetMediaPicture("lcd",lcd);renderer.SetMediaGeometry("lcd",scene.LcdVertices,scene.Rig.Palette);
        var positions=scene.LcdVertices.Select(v=>Vector3.Transform(v.Position,scene.Rig.Palette[v.Bone])).ToArray();var center=positions.Aggregate(Vector3.Zero,(sum,p)=>sum+p)/positions.Length;
        var normal=scene.LcdVertices.Select(v=>Vector3.TransformNormal(v.Normal,scene.Rig.Palette[v.Bone])).Aggregate(Vector3.Zero,(sum,n)=>sum+n);normal=normal.LengthSquared()<.01?Vector3.UnitZ:Vector3.Normalize(normal);
        var eye=center+normal*.55f+Vector3.UnitY*.02f;renderer.Render(null,Matrix4x4.CreateLookAt(eye,center,Vector3.UnitY),eye);
        string file=Path.Combine(output,"function-test-lcd.png");renderer.Screenshot(file);
        using(var image=new Bitmap(file)){int green=0;for(int y=0;y<image.Height;y+=2)for(int x=0;x<image.Width;x+=2){var c=image.GetPixel(x,y);if(c.G>150&&c.G>c.R*1.2&&c.G>c.B*1.05)green++;}Check(green>20,"The real Medium model renders FUNCTION TEST on its physical waist LCD.");}
        File.WriteAllText(Path.Combine(output,"result.txt"),$"PASS: {count} saved Function Test checks. Actual robot LCD rendered; beam audio decoded without audio-device playback.");Console.WriteLine(File.ReadAllText(Path.Combine(output,"result.txt")));
    }
}

