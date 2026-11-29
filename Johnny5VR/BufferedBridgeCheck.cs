using Johnny5.VrBridge;
namespace Johnny5VR;
internal sealed partial class ViewerWindow
{
    private async Task CheckBufferedBridge()
    {
        var bridge=editor!;string id=Guid.NewGuid().ToString();var results=new List<string>();
        void Check(bool ok,string message){if(!ok)throw new InvalidOperationException(message);results.Add("PASS: "+message);}
        try
        {
            bridge.SuspendBuffered(id);
            var reply=await bridge.BufferedRequestAsync(new(){Action="begin",Id=id,Token=lastEditorFrame!.Pose!.Token,Tracks=VrRecordingTracks.LeftArm,PlayerProcess=Environment.ProcessId});
            var session=reply.Session!;Check(session.Model!=""&&session.Profile.Bodies.ContainsKey("B_ElbowLeft"),"Real pipe returns model, calibration and sequence snapshot.");
            await bridge.BufferedRequestAsync(new(){Action="arm",Id=id});
            await Task.Delay(250);long captures=bridge.DesktopFrames;int frames=editorFrames;
            double clock=0;var take=new BufferedNativeTake(session,Path.Combine(Diagnostics.Folder,"BufferedBridgeChecks")){TestClock=()=>clock,Armed=true,OriginTick=System.Diagnostics.Stopwatch.GetTimestamp()};
            var definition=ServoAnimator.BodyControlCatalog.Find(ServoAnimator.ServoNames.B_ElbowLeft);var setting=session.Profile.Bodies["B_ElbowLeft"];
            double target=setting.Map(35,definition);
            for(int i=1;i<=900;i++){clock=i/90d;take.Capture(new("test",id,1/90f,60,new(){{"B_ElbowLeft",(float)target},{"NeckTurn",80}}));}
            await Task.Delay(1200);
            Check(bridge.DesktopFrames==captures&&editorFrames==frames,"Both scene traffic and desktop captures stay paused while Editor heartbeat remains responsive.");
            var previewSettings=System.Text.Json.JsonSerializer.Deserialize<ViewerSettings>(System.Text.Json.JsonSerializer.Serialize(settings))!;
            previewSettings.Robot=session.Model;previewSettings.BufferedProfile=session.Profile;previewSettings.PlaybackStage=session.Background.Stage;previewSettings.PlaybackEnvironment=session.Background;
            previewSettings.AuthoredPropPlacement=true;previewSettings.Backdrop=session.Background.BackgroundMode==ServoAnimator.UrdfBackgroundMode.Urdf3D?session.Background.Stage.ModelFile:"";
            string snapshot=Path.Combine(Diagnostics.Folder,"buffered-preview-sequence.json");File.WriteAllText(snapshot,session.DocumentJson);
            var prepared=await Task.Run(()=>
            {
                var native=new UrdfReader().Load(previewSettings);var show=PlaybackLibrary.Load(settings.ConfigFolder,new(snapshot,"Buffered preview",false,""));
                return(Scene:native,Show:show);
            });
            using(var local=new PlaybackPlayer())
            {
                local.Load(prepared.Show);var pose=local.PoseAt(session.Start);
                var baseline=pose.Where(p=>p.Value.Servo!="B_ElbowLeft").ToArray();
                pose["servo:B_ElbowLeft"]=(Math.Round(take.Limiter.Values["B_ElbowLeft"]),session.Start+.1,"B_ElbowLeft");
                Check(baseline.All(p=>pose[p.Key]==p.Value),"Local overdub retains existing unarmed timeline controls.");
                var rig=prepared.Scene.Rig!;rig.Apply(pose);renderer!.Upload(prepared.Scene);renderer.UpdatePose(rig.Palette);renderer.Apertures=rig.Apertures;
                await Task.Delay(150);string image=Path.Combine(Diagnostics.Folder,"buffered-native-preview.png");renderer.Screenshot(image);Diagnostics.VerifyScreenshot(image);
                Check(!renderer.Live,"Player renders the local calibrated model while Editor scene traffic is suspended.");
                renderer.ApplyLive(lastEditorFrame!,settings);
            }
            var clip=await take.Finish();Check(clip.Frames.Length==901&&clip.Keys.SequenceEqual(new[]{"B_ElbowLeft"}),"All 900 Player samples survive with only the armed arm recorded.");
            await bridge.BufferedRequestAsync(new(){Action="finish",Id=id});
            var complete=await bridge.BufferedRequestAsync(clip);Check(complete.Message.Contains("900")||complete.Message.Contains("901"),"Full compressed take returns over the live pipe for draft review.");
            var duplicate=await bridge.BufferedRequestAsync(clip);Check(duplicate.Message==complete.Message,"Repeated transfer is idempotent over the live pipe.");
            File.WriteAllLines(Path.Combine(Diagnostics.Folder,"buffered-bridge-results.txt"),results);
            bridge.ResumeBuffered();
            for(int i=0;i<100&&lastEditorFrame?.Pose?.HasTake!=true;i++)await Task.Delay(50);
            Check(lastEditorFrame?.Pose?.HasTake==true,"Editor resumes scene streaming and exposes the buffered take for review.");
            bridge.Recording(new(Guid.NewGuid().ToString(),lastEditorFrame!.Pose!.Token,VrRecordingAction.Discard,VrRecordingTracks.LeftArm));
            for(int i=0;i<100&&lastEditorFrame?.Pose?.HasTake==true;i++)await Task.Delay(50);
            Check(lastEditorFrame?.Pose?.HasTake==false,"Discard restores the original Editor sequence after bulk transfer.");
            File.WriteAllLines(Path.Combine(Diagnostics.Folder,"buffered-bridge-results.txt"),results);poseSmokePhase=12;
        }
        catch(Exception ex)
        {
            File.WriteAllText(Path.Combine(Diagnostics.Folder,"buffered-bridge-results.txt"),string.Join(Environment.NewLine,results)+Environment.NewLine+ex);Environment.ExitCode=1;
            try{await bridge.BufferedRequestAsync(new(){Action="cancel",Id=id});}catch{}
            bridge.ResumeBuffered();bridge.RequestClose();waitingForEditorClose=true;
        }
    }
}
