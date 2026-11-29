using System.Numerics;
using System.Text.Json;
using ServoAnimator;
namespace Johnny5VR;
internal static class PlaybackVisualChecks
{
    internal static void Run(string? output)
    {
        string folder=output??Path.Combine(Diagnostics.Folder,"playback-visual-check");Directory.CreateDirectory(folder);
        string root=Path.Combine(folder,"Config");Directory.CreateDirectory(root);int count=0;
        void Check(bool okay,string message){if(!okay)throw new InvalidOperationException(message);count++;Console.WriteLine("PASS: "+message);}
        string robot=Path.Combine(root,"robot.urdf");File.WriteAllText(robot,"""
        <robot name="LCD fixture"><link name="head_link"><visual name="body"><origin xyz="0 0 .5"/><geometry><box size=".2 .4 1"/></geometry></visual>
        <visual name="johnny5_lcd_screen"><origin xyz=".115 0 .6"/><geometry><box size=".002 .12 .22"/></geometry></visual></link></robot>
        """);
        new UrdfModelSettings{ModelFile=robot}.Save(root);
        var initial=new UrdfPresentationSettings{BackgroundMode=UrdfBackgroundMode.Studio,Stage=new(){RobotX=1,RobotY=2,HeadingDegrees=30}};
        string change=new BackdropCommand{Background=new(){BackgroundMode=UrdfBackgroundMode.Color,BackgroundColor="#112233",Stage=new(){RobotX=99}} ,Apply=new(){Background=true}}.ToJson();
        string placed=new BackdropCommand{Background=new(){BackgroundMode=UrdfBackgroundMode.Studio,Stage=new(){RobotX=3,RobotY=4,HeadingDegrees=45}},Apply=new(){Background=true,Placement=true},Framing=new(){Distance=10}}.ToJson();
        EffectCue[] changes=[new("URDFBackground",2,change),new("LoadBackdrop",5,placed)];
        var at3=PlaybackEnvironment.Resolve(root,initial,changes,3);
        Check(at3.Background.BackgroundMode==UrdfBackgroundMode.Color&&at3.Background.Stage.RobotX==1,"Background-only commands preserve robot placement.");
        var at6=PlaybackEnvironment.Resolve(root,initial,changes,6);
        Check(at6.Background.Stage.RobotX==3&&at6.Background.Stage.HeadingDegrees==45&&at6.PlacementTime==5,"Scene commands apply saved staging without requiring authored VR camera moves.");
        var before=PlaybackEnvironment.Resolve(root,initial,changes,0);Check(before.Background.BackgroundMode==UrdfBackgroundMode.Studio&&before.Background.Stage.RobotX==1,"Backward seeking restores the original environment.");
        var poses=new VrEnvironmentPoses(root,initial,changes);var pose=new Dictionary<string,(double Value,double Stamp,string Servo)>{{"servo:URDFStageX",(50,1,"URDFStageX")}};
        poses.ApplyPose(6,pose);Check(pose["servo:URDFStageX"].Value==300,"A later scene placement overrides older position commands.");
        pose["servo:URDFStageX"]=(600,5.5,"URDFStageX");poses.ApplyPose(6,pose);Check(pose["servo:URDFStageX"].Value==600,"Newer individual timeline movement takes control after a scene placement.");
        EffectCue[] beams=[new("UrdfBeam",1,"{\"direction\":\"Out\",\"seconds\":2}"),new("UrdfBeam",4,"{\"direction\":\"In\",\"seconds\":2}")];
        Check(BeamPlayback.At(beams,0).Visible==1&&BeamPlayback.At(beams,3).Visible==0,"Beam Out hides the robot after dematerializing.");
        Check(BeamPlayback.At(beams,4).Visible==0&&BeamPlayback.At(beams,6).Visible==1,"Beam In restores the robot after materializing.");
        Check(BeamPlayback.At(beams,2).Active&&BeamPlayback.At(beams,2).Glow>.9f,"The beam has a visible transition and glow.");
        Check(BeamPlayback.At([beams[1]],0).Visible==0&&BeamPlayback.At(beams,1.1).Visible>.9,"Beam state is deterministic when replaying and seeking.");
        Check(BeamSettings.Read("{\"particles\":false,\"sound\":\"none\",\"volume\":25}") is {Particles:false,Sound:"none",Volume:25},"Beam particle, mute and volume settings are honored.");
        using(var movie=new PlaybackPlayer())
        {
            var first=new PlaybackSequence("a","A",3,[],[],false,"",[]){Effects=[new("LcdShow",0,"{\"text\":\"Carry\"}"),beams[0]]};
            var second=new PlaybackSequence("b","B",3,[],[],false,"",[]);
            movie.Load(new("Movie",[first,second],[]));movie.Next();
            Check(BeamPlayback.At(movie.Effects,0).Visible==0&&movie.Effects.Any(c=>c.Servo=="LcdShow"),"Movie transitions retain a beamed-out robot and the last LCD content.");
            movie.Stop();Check(BeamPlayback.At(movie.Effects,0).Visible==1,"Restarting the movie clears carried beam state.");
        }
        string image=Path.Combine(root,"image.png");using(var bitmap=new Bitmap(100,100)){using var g=Graphics.FromImage(bitmap);g.Clear(System.Drawing.Color.Red);g.FillRectangle(Brushes.Blue,50,0,50,100);bitmap.Save(image);}
        var lcd=LcdSettings.Read("{\"text\":\"FUNCTION TEST\",\"color\":\"#7CFFB2\"}").Picture(root);
        Check(lcd.Pixels.Where((v,i)=>i%4==1).Any(v=>v>180),"LCD text renders into a colored screen texture.");
        var picture=LcdSettings.Read("{\"image\":\"image.png\",\"fit\":\"Contain\"}").Picture(root);
        Check(picture.Pixels.Where((v,i)=>i%4==2).Any(v=>v>200)&&picture.Pixels.Where((v,i)=>i%4==0).Any(v=>v>200),"LCD image commands retain picture colors and fit.");
        var sequenceJson=new{durationSeconds=8,commands=new object[]{new{servo="LcdShow",offsetSeconds=1,value="{\"text\":\"FUNCTION TEST\"}"},new{servo="UrdfBeam",offsetSeconds=2,value="{\"direction\":\"Out\",\"seconds\":2}"},new{servo="URDFBackground",offsetSeconds=4,value=change},new{servo="LoadBackdrop",offsetSeconds=6,value=placed}}};
        File.WriteAllText(Path.Combine(root,"sequence.json"),JsonSerializer.Serialize(sequenceJson));var show=PlaybackLibrary.Load(root,new("sequence.json","Visual checks",false,""));
        Check(show.Warnings.Length==0&&show.Sequences[0].Effects.Length==4,"The sequence parser recognizes LCD, beam and environment commands without unsupported-feature warnings.");
        var settings=new ViewerSettings{ConfigFolder=root,Robot=robot,Backdrop="",Distance=2};var scene=new UrdfReader().Load(settings);
        Check(scene.LcdVertices.Length>0&&scene.LcdVertices.All(v=>float.IsFinite(v.UV.X+v.UV.Y)),"The model's actual LCD mesh has valid texture coordinates.");
        using var window=new System.Windows.Forms.Form{Width=800,Height=600};_ =window.Handle;using var renderer=new Renderer(window.Handle,800,600);renderer.Upload(scene);scene.Rig!.Apply(new());renderer.UpdatePose(scene.Rig.Palette);
        renderer.SetMediaPicture("lcd",lcd);renderer.SetMediaGeometry("lcd",scene.LcdVertices,scene.Rig.Palette);
        var eye=new Vector3(0,.6f,0);var view=Matrix4x4.CreateLookAt(eye,new(0,.6f,-2),Vector3.UnitY);renderer.Render(null,view,eye);
        string textFile=Path.Combine(folder,"lcd-text.png");renderer.Screenshot(textFile);
        using(var rendered=new Bitmap(textFile)){int green=0;for(int y=0;y<rendered.Height;y++)for(int x=0;x<rendered.Width;x++){var c=rendered.GetPixel(x,y);if(c.G>150&&c.G>c.R*1.2&&c.G>c.B*1.05)green++;}Check(green>5,"Actual D3D output shows the LCD text on the robot.");}
        renderer.SetMediaPicture("lcd",picture);renderer.Render(null,view,eye);renderer.Screenshot(Path.Combine(folder,"lcd-image.png"));
        renderer.BeamState=BeamPlayback.At(beams,3);renderer.SetMediaGeometry("lcd",scene.LcdVertices,scene.Rig.Palette,0);renderer.Render(null,view,eye);renderer.Screenshot(Path.Combine(folder,"beam-hidden.png"));
        using(var original=new Bitmap(textFile))using(var hidden=new Bitmap(Path.Combine(folder,"beam-hidden.png"))){int different=0;for(int y=0;y<600;y+=2)for(int x=0;x<800;x+=2)if(original.GetPixel(x,y)!=hidden.GetPixel(x,y))different++;Check(different>500,"Beam Out removes the robot from real D3D output while leaving the environment.");}
        var bg=new UrdfPresentationSettings{BackgroundMode=UrdfBackgroundMode.MovingImage,BackgroundImage="image.png"};
        var a=ViewerWindow.EnvironmentVertices(scene,bg,0,1);var b=ViewerWindow.EnvironmentVertices(scene,bg,4,1);
        Check(a.Select(v=>v.Position).SequenceEqual(b.Select(v=>v.Position))&&!a.Select(v=>v.UV).SequenceEqual(b.Select(v=>v.UV)),"Moving image backdrops animate the picture while their VR surface remains fixed in the world.");
        renderer.BeamState=new(1,0,false,null,0,0);renderer.HideMedia("lcd");renderer.SetMediaPicture("environment",TvImage.Load(image));renderer.SetMediaGeometry("environment",a);renderer.Render(null,view,eye);renderer.Screenshot(Path.Combine(folder,"image-environment.png"));
        using(var backdrop=new Bitmap(Path.Combine(folder,"image-environment.png"))){var left=backdrop.GetPixel(50,80);var right=backdrop.GetPixel(750,80);Check(left.R>left.B&&right.B>right.R,"VR backdrop images retain their left-to-right orientation.");}
        string config=ViewerSettings.Load().ConfigFolder;string? video=Directory.Exists(Path.Combine(config,"TvMedia"))?Directory.EnumerateFiles(Path.Combine(config,"TvMedia"),"*.mp4").FirstOrDefault():null;
        if(video!=null)
        {
            using var player=new TvVideoPlayer();TvPicture? Wait(double time){TvPicture? frame=null;long deadline=Environment.TickCount64+10000;while(frame==null&&Environment.TickCount64<deadline){player.Sync(video,new(video,TvPictureFit.Cover,0,0,true,0),time,false,false);frame=player.TakePicture();Thread.Sleep(25);}return frame;}
            var first=Wait(.2);Check(first!=null,"Video environments decode real Media Foundation frames.");var second=Wait(2);Check(second!=null&&second.Version!=first!.Version,"Video backdrop seeking delivers a fresh frame.");
            renderer.SetMediaPicture("environment",second!);renderer.Render(null,view,eye);renderer.Screenshot(Path.Combine(folder,"video-environment.png"));
        }
        else throw new InvalidOperationException("Video regression needs an MP4 in the current Config/TvMedia folder.");
        File.WriteAllText(Path.Combine(folder,"result.txt"),$"PASS: {count} playback visual checks, including actual D3D LCD/beam/backdrop output and video decoding. Headset and audio-device tests not run.");
        Console.WriteLine(File.ReadAllText(Path.Combine(folder,"result.txt")));
    }
}



