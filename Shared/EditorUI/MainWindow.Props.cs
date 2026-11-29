using System.Windows.Media.Media3D;

namespace ServoAnimator;

public partial class MainWindow
{
    internal RobotHeadView PropPreviewSource => ApiUrdfView;
    private sealed class PropPlayback
    {
        internal object Commands,Document;
        internal string InkSurfaceKey;
        internal string Model, Background;
        internal UrdfPropTimeline Timeline;
        internal Dictionary<ServoNames,KeyframeTrack> Tracks;
        internal readonly Dictionary<(double,UrdfPropAnchor),Matrix3D> Hands=new();
        internal readonly Dictionary<(double Start,double Heading,double Spin,double Rotate,double Radius,double Trail),TrackForwardPath> Travel=new();
        internal long LastInkPaint;
        internal double LastInkSliceMilliseconds;
        internal UrdfInkRecorder Ink;   // whiteboard marker ink, worked out from the timeline
    }
    private readonly Dictionary<RobotHeadView,PropPlayback> _propPlayback=new();
    private bool _inkCatchUpQueued;
    private string _propPlaybackSourceKey;
    private void ApplyPropTimeline()
    {
        ForEachHeadView(view=>
        {
            if(view.StartupPreviewPending)return;
            if(!_orderedCommands.Any(c=>c.Servo==ServoNames.URDFProp&&!c.Disable))
            { view.ResetTimelineProps();_propPlayback.Remove(view);return; }
            string background=_backdropTimeline.GetValueOrDefault(view)?.Key;
            if(!_propPlayback.TryGetValue(view,out var playback)||!ReferenceEquals(playback.Document,_doc)||!Equals(playback.Commands,_propPlaybackSourceKey)||playback.Model!=view.LoadedModelFile)
            {
                try
                {
                    view.ResetTimelineProps();
                    playback=new() { Document=_doc,Commands=_propPlaybackSourceKey,Model=view.LoadedModelFile,Timeline=new(_orderedCommands),
                        Tracks=PropTracks(_orderedCommands,_doc.SplineServos) };
                    _propPlayback[view]=playback;
                }
                catch(Exception ex){view.ApplyPropFrames(Array.Empty<UrdfPropFrame>());ShowStatus("URDF Prop: "+ex.Message);return;}
            }
            try
            {
                Matrix3D Hand(double time,UrdfPropAnchor anchor)
                {
                    if(Math.Abs(time-_cursorTime)<1e-9)return view.PropHandTransform(anchor);
                    if(playback.Hands.TryGetValue((time,anchor),out var cached))return cached;
                    var resolved=SceneAt(view,time);
                    var preset=resolved.Settings;
                    string modelFile=SequenceRobotPath(_timelineSceneModels.GetValueOrDefault(view)?.Path??view.LoadedModelFile);
                    var frame=(preset.Framing??_urdfTimelineBaselines.GetValueOrDefault(view)??view.CaptureCurrentFraming()).Clone();
                    double start=resolved.PlacementTime;
                    double Value(ServoNames servo,double fallback)
                    {
                        var point=playback.Tracks.GetValueOrDefault(servo)?.At(time);
                        return point.HasValue&&point.Value.Stamp>=start?point.Value.Value:fallback;
                    }
                    double CameraValue(ServoNames servo,double fallback)
                    {var point=playback.Tracks.GetValueOrDefault(servo)?.At(time);return point.HasValue&&point.Value.Stamp>=resolved.CameraTime?point.Value.Value:fallback;}
                    frame.SpinDegrees=CameraValue(ServoNames.URDFSpin,frame.SpinDegrees);frame.RotateDegrees=CameraValue(ServoNames.URDFRotate,frame.RotateDegrees);
                    var origin=preset?.Background??_urdfConfig.Presentation;
                    var mode=origin.BackgroundMode;
                    var stage=mode==UrdfBackgroundMode.Urdf3D?origin.Stage?.Clone():null;
                    SplineCurve Curve(ServoNames servo)=>_rows.FirstOrDefault(r=>r.Servo==servo)?.SplineEnabled==true?_splineCurveIndex.GetValueOrDefault(servo):null;
                    if(stage!=null)
                    {
                        // Travel owns integration checkpoints. Recreating it per nib sample throws them away
                        // and repeatedly integrates the entire sequence on the UI thread.
                        var context=(Math.Max(0,start),stage.HeadingDegrees,frame.SpinDegrees,frame.RotateDegrees,view.CasterTurnRadius,view.CasterTrail);
                        if(!playback.Travel.TryGetValue(context,out var path))
                        {
                            if(playback.Travel.Count>=16)playback.Travel.Remove(playback.Travel.Keys.First());
                            playback.Travel[context]=path=new TrackForwardPath(_orderedCommands,context.Item1,stage.HeadingDegrees,
                                Curve(ServoNames.TrackForward),Curve(ServoNames.URDFStageHeading),
                                frame.SpinDegrees,frame.RotateDegrees,Curve(ServoNames.URDFSpin),Curve(ServoNames.URDFRotate),view.CasterTurnRadius,view.CasterTrail);
                        }
                        var travel=path.At(time);
                        stage.RobotX=Value(ServoNames.URDFStageX,stage.RobotX*100)/100+travel.X;
                        stage.RobotY=Value(ServoNames.URDFStageY,stage.RobotY*100)/100+travel.Y;
                        stage.HeadingDegrees=Value(ServoNames.URDFStageHeading,stage.HeadingDegrees);
                    }
                    cached=view.SamplePropHand(anchor,PropBodyRows(playback.Tracks,time),frame,stage,modelFile);playback.Hands[(time,anchor)]=cached;return cached;
                }
                var currentFrames=playback.Timeline.At(_cursorTime,Hand,view.PropPlacement,view.PropFloorTransform,view.PropMagnet);
                view.ApplyPropFrames(currentFrames);
                // Ink: sample the held markers' nibs from the start, a little per update, and draw what is written by now.
                if(playback.Timeline.HasMarkers(view.PropRoot))
                {
                    if(playback.Background!=background||playback.InkSurfaceKey==null)
                    {
                        var key=System.Text.Json.JsonSerializer.Serialize(view.WritingSurfaces(Array.Empty<(UrdfPropPlacement,Matrix3D)>()));
                        if(playback.InkSurfaceKey!=null&&playback.InkSurfaceKey!=key)playback.Ink=null;
                        playback.InkSurfaceKey=key;playback.Background=background;
                    }
                    playback.Ink??=new();
                    long inkStarted=System.Diagnostics.Stopwatch.GetTimestamp();
                    bool caughtUp=playback.Ink.Extend(_cursorTime,t=>view.MarkerNibs(playback.Timeline.At(t,Hand,view.PropPlacement,view.PropFloorTransform,view.PropMagnet)),3);
                    playback.LastInkSliceMilliseconds=System.Diagnostics.Stopwatch.GetElapsedTime(inkStarted).TotalMilliseconds;
                    if(!caughtUp&&IsRunning)playback.Ink.ObserveLive(_cursorTime,view.MarkerNibs(currentFrames));
                    if(!caughtUp&&!_inkCatchUpQueued)
                    {
                        // After a long seek, keep writing the record between frames until it reaches the cursor.
                        _inkCatchUpQueued=true;
                        Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Background,new Action(()=>{_inkCatchUpQueued=false;ApplyPropTimeline();}));
                    }
                    // Several short catch-up slices can run between render frames. Do not rebuild
                    // and upload the growing ink mesh for every slice. A completed seek still paints immediately.
                    long paintNow=System.Diagnostics.Stopwatch.GetTimestamp();
                    if(caughtUp||playback.LastInkPaint==0||System.Diagnostics.Stopwatch.GetElapsedTime(playback.LastInkPaint,paintNow).TotalMilliseconds>=1000d/30)
                    {
                        view.ApplyInk(playback.Ink.Strokes(_cursorTime));
                        playback.LastInkPaint=paintNow;
                    }
                }
                else view.ApplyInk(Array.Empty<UrdfInkStroke>());
            }
            catch(Exception ex){view.ApplyPropFrames(Array.Empty<UrdfPropFrame>());ShowStatus("URDF Prop: "+ex.Message);}
        });
    }
    internal static Dictionary<ServoNames,KeyframeTrack> PropTracks(IEnumerable<ServoCommand> commands,IEnumerable<string> splines)
    {
        var enabled=(splines??Array.Empty<string>()).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return commands.Where(c=>!c.Disable&&!c.Control.HasValue&&!ServoCommand.IsTextValued(c.Servo))
            .GroupBy(c=>c.Servo).ToDictionary(g=>g.Key,g=>new KeyframeTrack(g.OrderBy(c=>c.OffsetSeconds).GroupBy(c=>c.OffsetSeconds).Select(t=>t.Last())
                .Select(c=>new TimelineKeyframe(c.OffsetSeconds,c.NumericValue,c.BreakSpline)),enabled.Contains(g.Key.ToString())));
    }
    internal static IEnumerable<ServoStateRow> PropBodyRows(Dictionary<ServoNames,KeyframeTrack> tracks,double time)
        =>BodyControlCatalog.Controls.Select(c=>
        {
            var point=tracks.GetValueOrDefault(c.Servo)?.At(time);
            return new ServoStateRow(c.Servo){Value=point?.Value??0,Offset=point?.Stamp};
        });
}
