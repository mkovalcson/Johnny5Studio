using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Threading;
using System.Xml.Linq;
using Johnny5.VrBridge;
namespace ServoAnimator;
public partial class MainWindow
{
    private sealed class BufferedLease
    {
        internal required BufferedSession Session;internal required object Document;internal required string Fingerprint,Configuration;
        internal bool Enabled,Armed;internal long AudioTick,Heartbeat;internal int Player;
        internal readonly List<(RobotHeadView View,bool Paused)> Views=[];
    }
    private BufferedLease _vrBufferedLease;
    private DispatcherTimer _vrBufferedWatch;
    private double _vrBufferedAudioLead,_vrBufferedAudioDuration;
    private readonly Dictionary<string,BufferedReply> _vrBufferedReceipts=[];
    private BufferedReply HandleBufferedRecording(BufferedRequest request)
    {
        if(!Guid.TryParse(request.Id,out _))throw new InvalidDataException("Invalid buffered take ID.");
        if(request.Action=="complete"&&_vrBufferedReceipts.TryGetValue(request.Id,out var receipt))return receipt;
        if(request.Action=="begin")
        {
            if(_vrBufferedLease?.Session.Id==request.Id)return new(){Session=_vrBufferedLease.Session};
            if(_vrBufferedLease!=null||_vrRecording||VrHasTake||!VrPoseAllowed||_moviePlaybackActive||request.Token!=VrPoseToken()||request.Tracks==0||(request.Tracks&~VrRecordingTracks.All)!=0)
                throw new InvalidOperationException("Pause the sequence and keep/discard the previous take before buffered recording.");
            var source=VrEditorMode.Source??EmbeddedHeadView;var pose=CaptureVrPoseState(source);
            if(!pose.Handles.Any(h=>h.Key=="Servo:B_ShoulderRotateLeft"))throw new InvalidOperationException("Load a full-body model first.");
            double start=ServoCommand.TimeKey(_cursorTime),duration=request.Overdub?Math.Min(600,ContentEnd-start):600;
            if(duration<=.05)throw new InvalidOperationException("Move the cursor before the sequence end for overdub.");
            var profile=source.ExportBufferedFollowProfile(pose);
            var session=new BufferedSession{Id=request.Id,Token=request.Token,Model=source.LoadedModelFile,Start=start,Duration=duration,Tracks=request.Tracks,Profile=profile,Pose=pose,Background=source.CaptureBackground(),DocumentJson=_doc.ToJsonSnapshot()};
            var lease=new BufferedLease{Session=session,Document=_doc,Fingerprint=CurrentSequenceFingerprint(),Configuration=CurrentConfigurationFingerprint(),Enabled=((UIElement)Content).IsEnabled,Heartbeat=Stopwatch.GetTimestamp(),Player=request.PlayerProcess};
            ForEachHeadView(v=>{lease.Views.Add((v,v.CalibratedMotionPaused));v.CalibratedMotionPaused=true;});
            _vrBufferedLease=lease;((UIElement)Content).IsEnabled=false;
            _vrBufferedWatch??=new DispatcherTimer{Interval=TimeSpan.FromSeconds(1)};
            _vrBufferedWatch.Tick-=CheckBufferedLease;_vrBufferedWatch.Tick+=CheckBufferedLease;_vrBufferedWatch.Start();
            ShowStatus("Player recording prepared · Editor previews paused; timeline protected until the take returns.");
            return new(){Session=session};
        }
        var current=_vrBufferedLease??throw new InvalidOperationException("Buffered recording session expired. The Player's recovery take is preserved.");
        if(current.Session.Id!=request.Id)throw new InvalidOperationException("A different buffered take is active.");
        current.Heartbeat=Stopwatch.GetTimestamp();
        if(request.Action=="ping")return new(){Message="Editor paused"};
        if(request.Action=="arm")
        {
            CheckBufferedContext(current);
            if(!current.Armed)
            {
                _vrRecordingStart=current.Session.Start;_vrRecordingEnd=_vrRecordingStart;BeginVrBodyAudio();
                current.AudioTick=Stopwatch.GetTimestamp();current.Armed=true;_vrBufferedAudioLead=0;_vrBufferedAudioDuration=0;
            }
            return new(){AudioTick=current.AudioTick};
        }
        if(request.Action=="finish")
        {FinishVrBodyAudio();return new(){AudioTick=current.AudioTick};}
        if(request.Action=="cancel")
        {DiscardVrBodyAudio();ReleaseBufferedLease();return new(){Message="Buffered take cancelled; timeline unchanged."};}
        if(request.Action!="complete")throw new InvalidDataException("Unknown buffered recording operation.");
        CheckBufferedContext(current);BufferedWire.Validate(current.Session,request);
        // Validate the whole take before replacing the draft; no timeline mutation occurs here.
        var commands=new List<ServoCommand>();
        for(int i=0;i<request.Keys.Length;i++)
        {
            var servo=Enum.Parse<ServoNames>(request.Keys[i]);
            void Add(BufferedFrame frame)=>commands.Add(new(){Servo=servo,NumericValue=(int)Math.Round(frame.Values[i]),OffsetSeconds=ServoCommand.TimeKey(current.Session.Start+frame.Seconds),Speed=ServoSpeed.NoChange,Reason="Buffered VR body recording"});
            // Spline tangent construction depends on every keyframe. Preserve
            // all samples on spline-enabled channels, including stationary ones.
            if(_doc.SplineServos?.Contains(request.Keys[i])==true){foreach(var frame in request.Frames)Add(frame);continue;}
            var previous=request.Frames[0];Add(previous);double last=previous.Seconds;
            foreach(var frame in request.Frames.Skip(1))
            {
                if(Math.Round(frame.Values[i])!=Math.Round(previous.Values[i]))
                {
                    // Keep both ends of a constant run: this preserves the full
                    // sampled curve while avoiding millions of redundant holds.
                    if(previous.Seconds>last)Add(previous);
                    Add(frame);last=frame.Seconds;
                }
                previous=frame;
            }
            if(previous.Seconds>last)Add(previous);
        }
        FinishVrBodyAudio();
        _vrBufferedAudioLead=current.AudioTick>0?Math.Max(0,(request.OriginTick-current.AudioTick)/(double)Stopwatch.Frequency):0;_vrBufferedAudioDuration=request.Duration;
        _vrRecordedCommands.Clear();_vrRecordedCommands.AddRange(commands);_vrRecordedServos.Clear();
        foreach(string key in request.Keys)_vrRecordedServos.Add(Enum.Parse<ServoNames>(key));
        _vrRecordingStart=current.Session.Start;_vrRecordingEnd=ServoCommand.TimeKey(_vrRecordingStart+request.Duration);_vrRecordingTracks=current.Session.Tracks;
        _vrRecordingDocument=_doc;_vrRecordingFingerprint=CurrentSequenceFingerprint();
        _vrPoseTouched.Clear();ClearManualPoseOverrides();_vrPoseContext="";
        _vrRecordingMessage=$"Buffered take ready · {request.Frames.Length:N0} timestamped frames · {request.Duration:F2} s · Replay, Keep or Discard. Timeline unchanged.";
        var done=new BufferedReply{Message=_vrRecordingMessage};_vrBufferedReceipts[request.Id]=done;
        ReleaseBufferedLease();SetCursor(_vrRecordingStart);ShowStatus(_vrRecordingMessage);return done;
    }
    private void CheckBufferedContext(BufferedLease lease)
    {
        if(!ReferenceEquals(_doc,lease.Document)||CurrentSequenceFingerprint()!=lease.Fingerprint||CurrentConfigurationFingerprint()!=lease.Configuration||ServoCommand.TimeKey(_cursorTime)!=lease.Session.Start)
            throw new InvalidOperationException("The sequence, model, calibration or cursor changed during recording. Take retained in the Player; nothing was applied.");
    }
    private void CheckBufferedLease(object sender,EventArgs args)
    {
        var lease=_vrBufferedLease;if(lease==null)return;
        bool alive=false;try{alive=!Process.GetProcessById(lease.Player).HasExited;}catch(ArgumentException){}
        if(!alive||Stopwatch.GetElapsedTime(lease.Heartbeat).TotalSeconds>15)
        {DiscardVrBodyAudio();ReleaseBufferedLease();ShowStatus("Player disconnected · Editor resumed. Recover the buffered take from the Player's Diagnostics folder.");}
    }
    private void ReleaseBufferedLease()
    {
        var lease=_vrBufferedLease;_vrBufferedLease=null;_vrBufferedWatch?.Stop();if(lease==null)return;
        ((UIElement)Content).IsEnabled=lease.Enabled;foreach(var (view,paused) in lease.Views)view.CalibratedMotionPaused=paused;
    }
}
public sealed partial class RobotHeadView
{
    internal BufferedFollowProfile ExportBufferedFollowProfile(VrPoseState pose)
    {
        var profile=new BufferedFollowProfile{Servos=_servoConfiguration,Configuration=_urdfConfiguration};
        foreach(var handle in pose.Handles.Where(h=>h.Key.StartsWith("Servo:")))
        {string key=handle.Key[6..];profile.Values[key]=handle.Value;profile.Bounds[key]=[handle.Minimum,handle.Maximum];}
        var velocities=XDocument.Load(LoadedModelFile).Descendants("joint").ToDictionary(j=>(string)j.Attribute("name"),j=>double.TryParse((string)j.Element("limit")?.Attribute("velocity"),System.Globalization.CultureInfo.InvariantCulture,out double v)&&v>0?v:1e12);
        foreach(var definition in BodyControlCatalog.Controls.Where(d=>!BodyControlCatalog.IsGang(d.Servo)))
        {
            string key=definition.Servo.ToString();if(!profile.Values.ContainsKey(key))continue;
            profile.Bodies[key]=(_urdfConfiguration.BodySetting(definition)??BodyMotionSetting.Default(definition)).Clone();profile.Velocities[key]=velocities.GetValueOrDefault(definition.Joint,1e12);
        }
        foreach(var control in new[]{RobotControls.NeckTurn,RobotControls.NeckTiltLeft,RobotControls.NeckTiltRight})
        {
            var parent=control==RobotControls.NeckTurn?ServoNames.NeckTurn:ServoNames.NeckNodUp;var entry=_servoConfiguration.Get(control);if(entry==null)continue;
            double Rate(bool increasing)
            {
                if(_speedCalibration==null)return 0;var limits=CalibratedLimits(entry,_motionSpeeds.GetValueOrDefault(control,ServoSpeed.Default),increasing);
                double rate=double.IsPositiveInfinity(limits.Speed)&&double.IsFinite(limits.Acceleration)?Math.Sqrt(limits.Acceleration*Math.Max(0,entry.MaxPwm-entry.MinPwm)):limits.Speed;
                return double.IsFinite(rate)?rate:1e12;
            }
            profile.Pulses[control.ToString()]=new(ServoPulseMapping.ToPulse(_servoConfiguration,parent,entry,-100),ServoPulseMapping.ToPulse(_servoConfiguration,parent,entry,0),ServoPulseMapping.ToPulse(_servoConfiguration,parent,entry,100),Rate(true),Rate(false));
        }
        // The serialized copy isolates the snapshot from subsequent UI/config changes.
        return JsonSerializer.Deserialize<BufferedFollowProfile>(JsonSerializer.Serialize(profile,BufferedWire.Options),BufferedWire.Options);
    }
}

