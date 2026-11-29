using System.Numerics;

namespace Johnny5VR;

// --tv-check: the TV screen in the detailed Matrix backdrop, the TV timeline, TV media decoding, the
// headset shot, and an actual rendered frame with a picture on the screen (Diagnostics/tv-check.png).
internal static class TvChecks
{
    internal static void Run(ViewerSettings settings)
    {
        int passed=0;
        void Check(bool ok,string message){if(!ok)throw new InvalidOperationException("TV check failed: "+message);passed++;Console.WriteLine("PASS: "+message);}
        settings.Robot="Models/Robots/MediumWeight/johnny5_head.urdf";
        settings.Backdrop="Models/Scenery/MatrixConstruct/MatrixConstruct_detailed.urdf";
        settings.PlaybackStage=null;
        var scene=new UrdfReader().Load(settings);
        var screen=scene.TvScreen(TvFrontSettings.DefaultScreen);
        Check(screen!=null,"The detailed Matrix backdrop has a TV screen.");
        Check(Math.Abs(screen!.Width-.6432f*settings.Scale)<.002f*settings.Scale&&Math.Abs(screen.Height-.4992f*settings.Scale)<.002f*settings.Scale,$"The screen is the CRT face's size ({screen.Width:0.####} x {screen.Height:0.####}).");
        Check(screen.Up.Y>.99f&&Vector3.Dot(scene.StageOrigin-screen.Center,screen.Normal)>0,"The screen stands upright and faces the room.");
        Check(screen.Exponent==5,"The console TV's screen has its rounded CRT outline (superellipse exponent 5).");

        EffectCue[] cues=[new("TvFront",1,"{\"seconds\":3,\"fill\":0.85}"),new("TvShow",2,"{\"path\":\"TvMedia/clip.mp4\",\"startSeconds\":1.5}"),new("TvReturn",10,"{\"seconds\":2}")];
        Check(!TvPlayback.StateAt(cues,.9).Active,"Nothing happens before TV Front.");
        var gliding=TvPlayback.StateAt(cues,2.5);
        Check(gliding.Active&&Math.Abs(gliding.Weight-.5)<1e-9&&!gliding.Arrived&&gliding.Opacity==0,"Halfway through the glide the view is half way and the picture is hidden.");
        var arrived=TvPlayback.StateAt(cues,4.15);
        Check(arrived.Arrived&&Math.Abs(arrived.Opacity-.5)<1e-9&&Math.Abs(arrived.MediaSeconds-1.65)<1e-9,"After arriving the picture fades in and the video counts from the arrival plus its start.");
        var returning=TvPlayback.StateAt(cues,11);
        Check(returning.Active&&Math.Abs(returning.Weight-.5)<1e-9&&returning.Opacity==0,"TV Return glides back with the picture faded out.");
        Check(!TvPlayback.StateAt(cues,12.01).Active,"After TV Return the TV releases the view.");
        Check(TvPlayback.StateAt([new("TvFront",0,"{\"seconds\":99}")],1).Front==null,"Invalid TV Front settings are ignored, as in the editor.");

        var contain=Renderer.FitTransform(TvPictureFit.Contain,4/3f,16/9f);
        Check(contain.X==1&&Math.Abs(contain.Y-4/3f)<1e-5,"Contain letterboxes a wide picture on a 4:3 screen.");
        var cover=Renderer.FitTransform(TvPictureFit.Cover,4/3f,16/9f);
        Check(Math.Abs(cover.X-.75f)<1e-5&&cover.Y==1,"Cover crops a wide picture's sides.");

        // The headset shot: standing in front of the screen, facing it, at the tracked floor height.
        float distance=screen.FitDistance(Math.Tan(19*Math.PI/180),16/9.0,.85);
        var head=Matrix4x4.CreateTranslation(.3f,1.6f,.2f);var shot=new Locomotion();
        shot.Teleport(head,screen.Center+screen.Normal*distance,screen.Center);
        var world=head*shot.Origin;var feet=screen.Center+screen.Normal*distance;
        Check(Math.Abs(world.Translation.X-feet.X)<1e-3&&Math.Abs(world.Translation.Z-feet.Z)<1e-3&&Math.Abs(world.Translation.Y-(1.6f+feet.Y))<1e-3,"TV Front places the viewer's head in front of the screen.");
        var forward=Vector3.TransformNormal(-Vector3.UnitZ,world);var toward=Vector3.Normalize(new Vector3(screen.Center.X-world.Translation.X,0,screen.Center.Z-world.Translation.Z));
        Check(Vector3.Dot(Vector3.Normalize(forward with{Y=0}),toward)>.999f,"TV Front turns the viewer to face the screen.");
        var half=VrSession.Blend(Matrix4x4.Identity,shot.Origin,.5f);
        Check(Vector3.Distance(half.Translation,shot.Origin.Translation*.5f)<1e-4,"The glide moves the view smoothly between the two places.");

        // Media: a real TV video and image from the configuration, when present.
        string media=Path.Combine(settings.ConfigFolder,"TvMedia");
        var video=Directory.Exists(media)?Directory.EnumerateFiles(media,"*.mp4").FirstOrDefault():null;
        TvPicture? picture=null;
        if(video!=null)
        {
            using var player=new TvVideoPlayer();var show=new TvShowSettings(video,TvPictureFit.Contain,0,0,false,0);
            TvPicture? Wait(double seconds)
            {
                var stop=Environment.TickCount64+8000;TvPicture? got=null;
                while(Environment.TickCount64<stop&&got==null){player.Sync(video,show,seconds,false,false);got=player.TakePicture();Thread.Sleep(30);}
                return got;
            }
            var first=Wait(1);
            Check(first!=null&&first.Pixels.Where((b,i)=>i%4!=3).Any(b=>b>16),$"TV video decodes a picture ({Path.GetFileName(video)}, {first?.Width}x{first?.Height}).");
            Check(player.Duration is >1,$"TV video length is known ({player.Duration:0.0} s).");
            Thread.Sleep(200);var second=Wait(Math.Min(4,(player.Duration??5)-.5));
            Check(second!=null&&second.Version!=first!.Version,"Seeking the TV video shows a new picture.");
            picture=second;
        }
        else Console.WriteLine("SKIP: no TvMedia video to decode.");
        var image=Directory.Exists(media)?Directory.EnumerateFiles(media,"*.png").FirstOrDefault():null;
        if(image!=null){var still=TvImage.Load(image);Check(still.Width>0&&still.Pixels.Length==still.Width*still.Height*4,"TV images load as pictures.");picture??=still;}

        // A real D3D11 frame looking at the TV with the picture on it.
        if(picture!=null)
        {
            using var form=new Form{Width=960,Height=540,ShowInTaskbar=false,FormBorderStyle=FormBorderStyle.None,StartPosition=FormStartPosition.Manual,Location=new(-4000,-4000)};
            form.Show();
            using var renderer=new Renderer(form.Handle,960,540);
            renderer.Upload(scene);renderer.TvScreen=screen;renderer.TvOpacity=1;renderer.TvFit=TvPictureFit.Contain;renderer.SetTvPicture(picture);
            float previewDistance=screen.FitDistance(Math.Tan(Math.PI/6)*960/540,960/540.0,.85);
            var eye=screen.Center+screen.Normal*previewDistance;
            renderer.Render(null,Matrix4x4.CreateLookAt(eye,screen.Center,Vector3.UnitY),eye);
            string png=Path.Combine(Diagnostics.Folder,"tv-check.png");renderer.Screenshot(png);
            using var shotImage=new Bitmap(png);var middle=shotImage.GetPixel(shotImage.Width/2,shotImage.Height/2);
            int bx=(int)Math.Clamp(shotImage.Width*.97,0,shotImage.Width-1);var edge=shotImage.GetPixel(bx,shotImage.Height/2);
            Check(middle!=edge,"The rendered frame shows the TV picture on the screen ("+png+").");
            // The same frame with square corners: only the corners differ, where the CRT's rounded outline masks the picture.
            var view=Matrix4x4.CreateLookAt(eye,screen.Center,Vector3.UnitY)*Matrix4x4.CreatePerspectiveFieldOfView(MathF.PI/3,960/540f,.03f,150);
            Point Pixel(Vector3 world){var p=Vector4.Transform(new Vector4(world,1),view);return new((int)((p.X/p.W+1)*480),(int)((1-p.Y/p.W)*270));}
            var corner=Pixel(screen.Center+screen.Right*(screen.Width/2*.985f)+screen.Up*(screen.Height/2*.985f));
            var side=Pixel(screen.Center+screen.Right*(screen.Width/2*.985f));
            renderer.TvScreen=screen with{Exponent=0};renderer.Render(null,Matrix4x4.CreateLookAt(eye,screen.Center,Vector3.UnitY),eye);
            string square=Path.Combine(Diagnostics.Folder,"tv-check-square.png");renderer.Screenshot(square);
            using var squareImage=new Bitmap(square);
            Check(shotImage.GetPixel(corner.X,corner.Y)!=squareImage.GetPixel(corner.X,corner.Y),"The rounded outline masks the picture's corners.");
            Check(shotImage.GetPixel(side.X,side.Y)==squareImage.GetPixel(side.X,side.Y),"The outline leaves the picture's straight sides alone.");
        }
        // The Mobile Whiteboard prop placed in the room: its writing surface is a screen facing the prop's front.
        settings.PlaybackStage=new ServoAnimator.UrdfStageSettings{ModelFile=settings.Backdrop,
            Props=[new("LibraryProps/MobileWhiteboard/model.urdf",X:-5.5,Y:2.5,Yaw:-35)]};
        var room=new UrdfReader().Load(settings);
        var board=room.TvScreen("whiteboard_screen_link");
        Check(board!=null&&Math.Abs(board.Width-1.75f*settings.Scale)<.002f*settings.Scale&&Math.Abs(board.Height-.95f*settings.Scale)<.002f*settings.Scale,$"A placed Mobile Whiteboard is a TV screen the size of its writing surface ({board?.Width:0.##} x {board?.Height:0.##}).");
        Check(room.TvScreen(TvFrontSettings.DefaultScreen) is {Exponent:5},"The backdrop's own TV is still found alongside the prop.");
        float yaw=-35*MathF.PI/180;var propFront=Vector3.Normalize(Vector3.TransformNormal(new Vector3(MathF.Cos(yaw),MathF.Sin(yaw),0),new Matrix4x4(0,0,1,0, 1,0,0,0, 0,1,0,0, 0,0,0,1)*Matrix4x4.CreateRotationY(settings.Heading*MathF.PI/180)));
        Check(Vector3.Dot(board!.Normal,propFront)>.999f&&board.Exponent==0,"The whiteboard's screen faces the way the prop is turned, with square corners.");
        Check(board.Ground.X>.95f&&board.Ground.Y>.95f&&room.TvScreen(TvFrontSettings.DefaultScreen)!.Ground==Vector3.Zero,"The whiteboard's margins are white; the TV's stay black.");
        if(picture!=null)
        {
            using var form=new Form{Width=960,Height=540,ShowInTaskbar=false,FormBorderStyle=FormBorderStyle.None,StartPosition=FormStartPosition.Manual,Location=new(-4000,-4000)};
            form.Show();
            using var renderer=new Renderer(form.Handle,960,540);renderer.Upload(room);
            // A three-quarter view of the whole whiteboard, then the TV Front shot with the picture on the board.
            var side=board.Center+board.Normal*2.6f+board.Right*1.6f-new Vector3(0,.15f,0);
            renderer.Render(null,Matrix4x4.CreateLookAt(side,board.Center-new Vector3(0,.35f,0),Vector3.UnitY),side);
            renderer.Screenshot(Path.Combine(Diagnostics.Folder,"tv-whiteboard-prop.png"));
            renderer.TvScreen=board;renderer.TvOpacity=1;renderer.TvFit=TvPictureFit.Contain;renderer.SetTvPicture(picture);
            renderer.Render(null,Matrix4x4.CreateLookAt(side,board.Center-new Vector3(0,.35f,0),Vector3.UnitY),side);
            string png=Path.Combine(Diagnostics.Folder,"tv-whiteboard-show.png");renderer.Screenshot(png);
            using var boardImage=new Bitmap(png);
            // A wide picture on the 1.84:1 board is pillarboxed; sample the margin just inside the board's left edge.
            var boardView=Matrix4x4.CreateLookAt(side,board.Center-new Vector3(0,.35f,0),Vector3.UnitY)*Matrix4x4.CreatePerspectiveFieldOfView(MathF.PI/3,960/540f,.03f,150);
            var at=Vector4.Transform(new Vector4(board.Center-board.Right*(board.Width/2*.97f),1),boardView);
            var margin=boardImage.GetPixel((int)((at.X/at.W+1)*480),(int)((1-at.Y/at.W)*270));
            Check(margin.R>230&&margin.G>230&&margin.B>230,$"A TV Show picture renders on the whiteboard with white margins ({png}).");
        }
        File.WriteAllText(Path.Combine(Diagnostics.Folder,"tv-check.txt"),$"PASS: {passed} TV screen, timeline, headset shot, media and render checks.");
        Console.WriteLine($"PASS: {passed} TV checks.");
    }
}
