using System.Diagnostics;
using System.Numerics;
using System.Text.Json;
using Johnny5.VrBridge;
using ServoAnimator;
namespace Johnny5VR;
internal sealed partial class ViewerWindow
{
    private BufferedNativeTake? bufferedTake;
    private BufferedRequest? bufferedPending;
    private bool bufferedPreparing,bufferedTransferring,bufferedCancelled;
    private BufferedSession? bufferedPendingSession;
    private PlaybackPlayer? beforeBufferedPlayer;
    private ViewerSettings? beforeBufferedSettings;
    private SceneData? beforeBufferedScene;
    private VrPropPlayback? bufferedProps;
    private SecondaryMotionPath? bufferedTravel;
    private VrPoseState? bufferedPose;
    private void RouteBodyMotion(VrMotionBatch batch)
    {
        if(bufferedTake is {Armed:true,Finishing:false} take)
        {
            take.Capture(batch);RenderBufferedPose();
            if(take.Seconds>=take.Session.Duration||take.RecoveryError!=null)_=FinishBufferedRecording();
        }
        else if(!bufferedPreparing&&!bufferedTransferring)editor?.Motion(batch);
    }
    private void RouteBodyRecording(VrRecordingRequest request)
    {
        if(request.Action is VrRecordingAction.Record or VrRecordingAction.Overdub){_=BeginBufferedRecording(request);return;}
        if(request.Action==VrRecordingAction.Stop&&(bufferedTake!=null||bufferedPreparing||bufferedTransferring))
        {if(bufferedPreparing)bufferedCancelled=true;if(bufferedTake?.Armed==true)_=FinishBufferedRecording();return;}
        if(bufferedPending!=null)
        {
            if(request.Action==VrRecordingAction.Discard){bufferedPending=null;bufferedPendingSession=null;status.Text="Local draft discarded; recovery file remains in Diagnostics/BufferedTakes.";return;}
            if(request.Action==VrRecordingAction.Keep){_=RetryBufferedTransfer();return;}
            status.Text="Send or discard the retained buffered take first.";return;
        }
        editor?.Recording(request);
    }
    private async Task BeginBufferedRecording(VrRecordingRequest request)
    {
        if(bufferedPreparing||bufferedTake!=null||bufferedPending!=null||editor==null||vr==null)return;
        bufferedPreparing=true;bufferedCancelled=false;vr.BodyMotion.BufferPreparing=true;vr.EditorPanel?.Hide();string id=Guid.NewGuid().ToString();
        try
        {
            editor.SuspendBuffered(id);
            var reply=await editor.BufferedRequestAsync(new(){Action="begin",Id=id,Token=request.Token,Tracks=request.Tracks,Overdub=request.Action==VrRecordingAction.Overdub,PlayerProcess=Environment.ProcessId});
            var session=reply.Session??throw new InvalidDataException("Editor did not prepare the buffered recording.");
            status.Text="Preparing local robot and sequence · Editor previews paused…";
            string folder=Path.Combine(Diagnostics.Folder,"BufferedTakes");Directory.CreateDirectory(folder);string snapshot=Path.Combine(folder,id+"-sequence.json");
            await File.WriteAllTextAsync(snapshot,session.DocumentJson);
            var next=JsonSerializer.Deserialize<ViewerSettings>(JsonSerializer.Serialize(settings))!;
            next.Robot=session.Model;next.PlaybackStage=session.Background.Stage;next.PlaybackEnvironment=session.Background;
            next.Backdrop=session.Background.BackgroundMode==UrdfBackgroundMode.Urdf3D?session.Background.Stage.ModelFile:"";next.AuthoredPropPlacement=true;next.BufferedProfile=session.Profile;
            var prepared=await Task.Run(()=>
            {
                var loaded=new UrdfReader().Load(next);var show=PlaybackLibrary.Load(next.ConfigFolder,new(snapshot,"Buffered recording",false,""));
                var local=new PlaybackPlayer();local.Load(show);
                var props=show.Sequences[0].PropCues.Length>0?new VrPropPlayback(next.ConfigFolder,show.Sequences[0],loaded,next.PlaybackStage,local.PoseAt,local.Epoch):null;
                return(Scene:loaded,Player:local,Props:props);
            });
            if(closing||vr==null||bufferedCancelled||!vr.BodyMotion.Following)throw new OperationCanceledException("Player closed during preparation.");
            bufferedTake=new(session,folder);beforeBufferedPlayer=player;beforeBufferedSettings=settings;beforeBufferedScene=scene;
            player=prepared.Player;settings=next;scene=prepared.Scene;bufferedProps=prepared.Props;
            bufferedTravel=new(player.Current!,player.PoseAt(session.Start),scene.Rig!.CasterRadius,scene.Rig.CasterTrail);
            renderer!.Upload(scene);if(bufferedProps!=null)renderer.PrepareTimelineProps(bufferedProps);
            var pose=session.Pose;bufferedPose=pose with{Token=session.Id,Editable=true,Recording=true,HasTake=false,RecordingMessage="Recording in Player · Editor preview suspended"};
            renderer.BufferedPose=bufferedPose;renderer.BufferedFloor=0;renderer.BufferedHeight=scene.RobotHeightMetres;
            await editor.BufferedRequestAsync(new(){Action="arm",Id=id});
            if(bufferedCancelled||closing)throw new OperationCanceledException("Recording cancelled during preparation.");
            player.BeginAt(session.Start);bufferedTake.OriginTick=Stopwatch.GetTimestamp();bufferedTake.Armed=true;
            bufferedPreparing=false;vr.BodyMotion.BufferPreparing=false;preparedSequence=PlaybackSceneKey();RenderBufferedPose();
            status.Text="Recording in Player · native tracking samples buffered · B stops and sends the take for review.";
        }
        catch(Exception ex)
        {
            Diagnostics.Log(ex);status.Text="Buffered recording could not start: "+ex.Message;
            if(editor!=null)try{await editor.BufferedRequestAsync(new(){Action="cancel",Id=id});}catch{}
            if(bufferedTake!=null)await bufferedTake.Finish();
            RestoreBufferedPreview();bufferedPreparing=false;if(vr!=null){vr.BodyMotion.BufferPreparing=false;vr.BodyMotion.Stop(status.Text,byUser:true);}
        }
    }
    private void RenderBufferedPose()
    {
        var take=bufferedTake;if(take==null||renderer==null||scene?.Rig is not {} rig||!take.Armed)return;
        double time=take.Session.Start+take.Seconds;
        player.Tick();
        if(!bufferedEnvironmentLoading&&preparedSequence!=PlaybackSceneKey())_=UpdateBufferedEnvironment(take);
        var pose=player.PoseAt(time);
        foreach(var (key,value) in take.Limiter.Values)
        {
            if(!take.Driven.Contains(key))continue;
            pose["servo:"+key]=(Math.Round(value),time,key);
        }
        rig.SetEffects(player.Effects,time);rig.Apply(pose,bufferedTravel?.At(time)??default);renderer.UpdatePose(rig.Palette);renderer.Apertures=rig.Apertures;
        renderer.UpdateSecondary(rig,player.MouthAmplitude,player.RgbFrame);
        if(bufferedProps!=null)renderer.UpdateTimelineProps(bufferedProps.Update(time,rig));
        UpdateTv();UpdateVisualPlayback(rig);renderer.UpdateEffects(rig.Bolts.Concat(BeamParticles()).ToArray());UpdateEffectAudio(rig);
        bufferedPose=rig.BufferedPose(bufferedPose! with{Cursor=time,RecordedSeconds=take.Seconds,RecordingMessage=$"Recording locally · {take.Frames.Count:N0} frames · {take.Seconds:F1} s"},take.Limiter.Values);
        renderer.BufferedPose=bufferedPose;
    }
    private bool bufferedEnvironmentLoading;
    private async Task UpdateBufferedEnvironment(BufferedNativeTake take)
    {
        if(player.Current is not {} sequence)return;
        bufferedEnvironmentLoading=true;preparedSequence=PlaybackSceneKey();
        var basis=settings;double time=player.Position;
        try
        {
            var selection=await Task.Run(()=>PlaybackLibrary.Scene(basis.ConfigFolder,sequence.SceneReference,take.Session.Model,basis.Backdrop,sequence.RobotModelReference,sequence.SceneryModelReference,sequence.StartingSetup,sequence.Effects,time,true));
            if(bufferedTake!=take||!take.Armed)return;
            string StageKey(UrdfStageSettings? stage)=>JsonSerializer.Serialize(stage);
            if(selection.Backdrop==basis.Backdrop&&StageKey(selection.Stage)==StageKey(basis.PlaybackStage))
            {settings.PlaybackEnvironment=selection.Background;settings.EnvironmentTime=selection.EnvironmentTime;return;}
            var next=JsonSerializer.Deserialize<ViewerSettings>(JsonSerializer.Serialize(basis))!;
            // A background command may change scenery, never the captured robot
            // or calibration. Keep the tracking clock running during scene I/O.
            next.Robot=take.Session.Model;next.BufferedProfile=take.Session.Profile;next.AuthoredPropPlacement=true;
            next.Backdrop=selection.Backdrop;next.PlaybackStage=selection.Stage;next.PlaybackEnvironment=selection.Background;next.EnvironmentTime=selection.EnvironmentTime;
            var loaded=await Task.Run(()=>new UrdfReader().Load(next));
            if(bufferedTake!=take||!take.Armed)return;
            var props=sequence.PropCues.Length>0?new VrPropPlayback(next.ConfigFolder,sequence,loaded,next.PlaybackStage,player.PoseAt,player.Epoch):null;
            renderer!.Upload(loaded);scene=loaded;settings=next;bufferedProps=props;
            if(props!=null)renderer.PrepareTimelineProps(props);
            bufferedTravel=new(sequence,player.PoseAt(take.Session.Start),loaded.Rig!.CasterRadius,loaded.Rig.CasterTrail);
            renderer.BufferedHeight=loaded.RobotHeightMetres;
        }
        catch(Exception ex){Diagnostics.Log(ex);status.Text="Recording continues; background change could not load: "+ex.Message;}
        finally{bufferedEnvironmentLoading=false;}
    }
    private async Task FinishBufferedRecording()
    {
        var take=bufferedTake;if(take==null||take.Finishing||bufferedTransferring)return;bufferedTransferring=true;
        try
        {
            var pendingTask=take.Finish();vr?.BodyMotion.Stop("Sending buffered take for review…",byUser:true);player.Stop();effectAudio.Dispose();environmentVideo.Stop();
            bufferedPending=await pendingTask;bufferedPendingSession=take.Session;
            if(editor!=null)await editor.BufferedRequestAsync(new(){Action="finish",Id=take.Session.Id});
            status.Text=$"Sending {bufferedPending.Frames.Length:N0} recording frames to Editor…";
            if(editor==null)throw new IOException("Editor disconnected.");
            var reply=await editor.BufferedRequestAsync(bufferedPending);bufferedPending=null;bufferedPendingSession=null;status.Text=reply.Message;
        }
        catch(Exception ex)
        {
            Diagnostics.Log(ex);status.Text="Buffered take retained for retry: "+ex.Message+" · "+take.RecoveryFile;
            if(editor!=null)try{await editor.BufferedRequestAsync(new(){Action="cancel",Id=take.Session.Id});}catch{}
        }
        finally{RestoreBufferedPreview();bufferedTransferring=false;}
    }
    private async Task RecoverBufferedRecording()
    {
        if(bufferedTake!=null||bufferedPreparing||bufferedTransferring||bufferedPending!=null){status.Text="Finish or discard the current take first.";return;}
        using var picker=new OpenFileDialog{Title="Recover Player body recording",Filter="Player body recording (*.j5body)|*.j5body",InitialDirectory=Path.Combine(Diagnostics.Folder,"BufferedTakes")};
        if(picker.ShowDialog(this)!=DialogResult.OK)return;
        try
        {
            var recovered=await Task.Run(()=>BufferedNativeTake.Recover(picker.FileName));bufferedPendingSession=recovered.Session;bufferedPending=recovered.Request;
            status.Text=$"Recovered {bufferedPending.Frames.Length:N0} motion samples. Open the original sequence at {recovered.Session.Start:F3}s with the original model/settings, then retry sending the retained take. Microphone recovery is separate.";
            BuildBodyRecordingMenu();
        }
        catch(Exception ex){Diagnostics.Log(ex);status.Text="Recovery could not load: "+ex.Message;}
    }
    private async Task RetryBufferedTransfer()
    {
        if(editor==null||bufferedPending==null)return;
        try
        {
            var original=bufferedPendingSession??throw new InvalidOperationException("Original take context is unavailable.");
            // Reopen only the same sequence/cursor/model/calibration. A retry must
            // never apply a retained performance to a different document.
            var current=lastEditorFrame?.Pose??throw new InvalidOperationException("Wait for the Editor state.");
            editor.SuspendBuffered(original.Id);
            var begin=await editor.BufferedRequestAsync(new(){Action="begin",Id=original.Id,Token=current.Token,Tracks=original.Tracks,PlayerProcess=Environment.ProcessId});
            var prepared=begin.Session??throw new InvalidOperationException("Editor could not reopen the take.");
            if(prepared.Start!=original.Start||prepared.Model!=original.Model||prepared.DocumentJson!=original.DocumentJson||JsonSerializer.Serialize(prepared.Profile,BufferedWire.Options)!=JsonSerializer.Serialize(original.Profile,BufferedWire.Options))
                throw new InvalidOperationException("Return to the original sequence, cursor and model settings before retrying this take.");
            var reply=await editor.BufferedRequestAsync(bufferedPending);bufferedPending=null;bufferedPendingSession=null;status.Text=reply.Message;
        }
        catch(Exception ex){status.Text="Take remains retained: "+ex.Message;try{await editor.BufferedRequestAsync(new(){Action="cancel",Id=bufferedPendingSession!.Id});}catch{}}
        finally{editor.ResumeBuffered();}
    }
    private void RestoreBufferedPreview()
    {
        if(beforeBufferedPlayer!=null){player.Dispose();player=beforeBufferedPlayer;beforeBufferedPlayer=null;}
        if(beforeBufferedSettings!=null){settings=beforeBufferedSettings;beforeBufferedSettings=null;scene=beforeBufferedScene;beforeBufferedScene=null;}
        bufferedTake=null;bufferedProps=null;bufferedPose=null;if(renderer!=null)renderer.BufferedPose=null;
        editor?.ResumeBuffered();if(lastEditorFrame!=null&&renderer!=null&&!closing)renderer.ApplyLive(lastEditorFrame,settings);
    }
}
internal sealed partial class AnimationRig
{
    internal VrPoseState BufferedPose(VrPoseState state,IReadOnlyDictionary<string,float> values)
    {
        return state with{Handles=state.Handles.Select(h=>
        {
            string key=h.Key.StartsWith("Servo:")?h.Key[6..]:"";var point=h.Anchor;
            if(Enum.TryParse<ServoNames>(key,out var servo)&&BodyControlCatalog.Find(servo) is {} definition&&jointsByName.TryGetValue(definition.Joint,out var joint)&&lastWorlds.TryGetValue(joint.Parent,out var parent))
                point=Vector3.Transform(Vector3.Zero,joint.Origin*parent*lastScene*placement);
            return h with{Value=values.GetValueOrDefault(key,h.Value),Anchor=point};
        }).ToArray()};
    }
}
