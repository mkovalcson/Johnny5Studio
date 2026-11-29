using Johnny5.VrBridge;
namespace ServoAnimator;
public partial class MainWindow
{
    private void RunBufferedEditorChecks(Action<bool,string> check,RobotHeadView source)
    {
        SetCursor(.1);var original=_doc.ToJsonSnapshot();int undo=_undoStack.Count;
        string id=Guid.NewGuid().ToString();
        var reply=HandleBufferedRecording(new(){Action="begin",Id=id,Token=VrPoseToken(),Tracks=VrRecordingTracks.LeftArm,PlayerProcess=Environment.ProcessId,Overdub=true});
        var session=reply.Session;
        check(session!=null&&session.Start==.1&&session.DocumentJson==original&&session.Duration>0,"Buffered overdub snapshots the sequence at its current cursor.");
        check(!((System.Windows.UIElement)Content).IsEnabled&&!IsRunning&&_vrBufferedLease!=null,"Editor remains responsive with editing protected and no Editor playback during local recording.");
        check(session.Profile.Bodies.ContainsKey("B_ElbowLeft")&&session.Profile.Bounds.ContainsKey("NeckTurn"),"Exported local profile includes model, body limits and head calibration.");
        string key="B_ElbowLeft";float start=session.Profile.Values[key];var bounds=session.Profile.Bounds[key];
        float end=Math.Clamp(start+10,bounds[0],bounds[1]);
        var request=new BufferedRequest{Action="complete",Id=id,Duration=.2,Keys=[key],Frames=[new(0,[start]),new(.1,[end]),new(.2,[end])]};
        HandleBufferedRecording(request);
        check(VrHasTake&&_doc.ToJsonSnapshot()==original&&_undoStack.Count==undo&&_vrBufferedLease==null&&((System.Windows.UIElement)Content).IsEnabled,"Bulk import resumes the Editor and creates a draft without changing the timeline or Undo.");
        HandleBufferedRecording(request);check(_vrRecordedCommands.Count==3,"Duplicate bulk-transfer receipt does not duplicate the draft.");
        ApplyVrRecordingRequest(new(Guid.NewGuid().ToString(),VrPoseToken(),VrRecordingAction.Keep,VrRecordingTracks.LeftArm));
        check(_undoStack.Count==undo+1&&!VrHasTake,"Keeping the locally recorded take is one Undo step.");
        UndoSteps(1);check(_doc.ToJsonSnapshot()==original,"One Undo restores the original sequence after buffered overdub.");
        SetCursor(.1);id=Guid.NewGuid().ToString();
        HandleBufferedRecording(new(){Action="begin",Id=id,Token=VrPoseToken(),Tracks=VrRecordingTracks.LeftArm,PlayerProcess=Environment.ProcessId});
        HandleBufferedRecording(new(){Action="cancel",Id=id});
        check(_vrBufferedLease==null&&_doc.ToJsonSnapshot()==original&&!VrHasTake&&((System.Windows.UIElement)Content).IsEnabled,"Cancellation restores Editor interaction with no timeline edit.");
        id=Guid.NewGuid().ToString();HandleBufferedRecording(new(){Action="begin",Id=id,Token=VrPoseToken(),Tracks=VrRecordingTracks.LeftArm,PlayerProcess=Environment.ProcessId});
        HandleBufferedRecording(new(){Action="complete",Id=id,Duration=.2,Keys=[key],Frames=[new(0,[start]),new(.05,[start]),new(.1,[end]),new(.15,[end]),new(.2,[end])]});
        check(_vrRecordedCommands.Count==((_doc.SplineServos?.Contains(key)==true)?5:4)&&_vrRecordedCommands.Any(c=>c.OffsetSeconds==.15&&c.NumericValue==(int)Math.Round(start)),"Import preserves the ends of stationary runs without adding redundant hold commands.");
        ApplyVrRecordingRequest(new(Guid.NewGuid().ToString(),VrPoseToken(),VrRecordingAction.Discard,VrRecordingTracks.LeftArm));
    }
}
