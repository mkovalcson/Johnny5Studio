namespace ServoAnimator;
public partial class MainWindow
{
    private sealed record BackdropTimelineState(string Key,UrdfFraming Before,BackdropCommand Preset,
        SceneTimelineResolver Timeline=null,object Source=null,double CameraTime=double.NegativeInfinity);
    private readonly Dictionary<RobotHeadView,BackdropTimelineState> _backdropTimeline=new();
    private readonly Dictionary<RobotHeadView,SceneViewState> _timelineSceneModels=new();
    private void RestoreTimelineSceneModels(){RestoreSceneViews(_timelineSceneModels.Values);_timelineSceneModels.Clear();}
    private object _backdropDocument;
    private double _activeBackdropTime,_activeStageTime;
    private TrackForwardPath _trackPath;
    private (double Start,double Heading,double Spin,double Rotate,double CasterRadius,double CasterTrail) _trackPathContext;
    private SceneTimelineResolver.Snapshot SceneAt(RobotHeadView view,double time) =>
        _backdropTimeline.GetValueOrDefault(view)?.Timeline?.At(time)
        ??new SceneTimelineResolver(StartingSequenceSetup(view.CaptureCurrentFraming()),_doc.Commands,ConfigRoot).At(time);
    private void ApplyBackdropTimeline()
    {
        if(ApiUrdfView?.StartupPreviewPending==true)return;
        if(!ReferenceEquals(_backdropDocument,_doc))
        {
            RestoreTimelineSceneModels();
            foreach(var entry in _backdropTimeline){entry.Key.SetTimelineBackground(null);entry.Key.ApplyFraming(entry.Value.Before);}
            RestoreSequenceModels();_trackPath=null;_backdropTimeline.Clear();_urdfTimelineBaselines.Clear();_backdropDocument=_doc;_sequenceBackgroundFile=null;
        }
        RefreshSequenceBackground();
        object source=(_doc,(object)_orderedCommands,_doc.UrdfSequenceSetup,_doc.UrdfRobotModelFile,_doc.UrdfSceneryModelFile,_sequenceBackgroundRevision,ConfigRoot);
        ForEachHeadView(view=>
        {
            _backdropTimeline.TryGetValue(view,out var previous);
            var before=previous?.Before??view.CaptureCurrentFraming();
            var rollback=new SceneViewState(view,view.LoadedModelFile,view.CurrentModelScene,view.CaptureCurrentFraming(),view.CaptureTimelineBackground(),view.CaptureStage());
            try
            {
                var timeline=previous?.Timeline;
                if(timeline==null||!Equals(previous.Source,source))
                    timeline=new(StartingSequenceSetup(before),_doc.Commands,ConfigRoot);
                var snapshot=timeline.At(_cursorTime);
                if(snapshot.Error!=null)throw new System.IO.InvalidDataException(snapshot.Error);
                _activeBackdropTime=snapshot.CameraTime;_activeStageTime=snapshot.PlacementTime;
                string key=timeline.GetHashCode()+"|"+snapshot.Time.ToString("R",System.Globalization.CultureInfo.InvariantCulture);
                if(previous?.Key!=key)
                {
                    var backdrop=snapshot.Settings;backdrop.Validate(ConfigRoot);
                    if(!string.IsNullOrWhiteSpace(_doc.UrdfRobotModelFile))
                    {
                        string path=ResolveSequenceAsset(_doc.UrdfRobotModelFile);
                        if(!_timelineSceneModels.ContainsKey(view))_timelineSceneModels[view]=new(view,view.LoadedModelFile,view.CurrentModelScene,before,view.CaptureTimelineBackground());
                        if(!PathsEqual(path,view.LoadedModelFile))
                        {
                            using var loading=ShowRobotModelLoading(path);
                            var model=PathsEqual(path,_sequencePreparedRobotPath)&&_sequencePreparedRobot!=null
                                ?UrdfScene.LoadPrepared(_sequencePreparedRobot,deferTreads:false):UrdfScene.Load(path);
                            view.InstallModel(path,model,backdrop.Framing??before);
                        }
                    }
                    else if(_timelineSceneModels.Remove(view,out var original)&&original.Model!=null&&!ReferenceEquals(view.CurrentModelScene,original.Model))
                        view.InstallModel(original.Path,original.Model,before);
                    view.PrepareBackdrop(backdrop.Background);
                    view.SetTimelineBackground(backdrop.Background);
                    bool resetCamera=previous==null||!ReferenceEquals(previous.Timeline,timeline)||previous.CameraTime!=snapshot.CameraTime;
                    if(resetCamera){view.ApplyFraming(backdrop.Framing??before);_urdfTimelineBaselines.Remove(view);}
                    previous=new(key,before,backdrop,timeline,source,snapshot.CameraTime);_backdropTimeline[view]=previous;
                    _trackPath=null;
                }
                var stage=view.CaptureStage();if(stage==null)return;
                var initial=previous.Preset.Background.Stage??new();
                double Value(ServoNames servo,double fallback,double since)=>_rows.FirstOrDefault(r=>r.Servo==servo&&r.Offset.HasValue&&r.Offset.Value>=since)?.Value??fallback;
                foreach(var camera in UrdfCameraCommands.StageChannels)
                    UrdfCameraCommands.Write(stage,camera,Value(camera,UrdfCameraCommands.Read(initial,camera),snapshot.CameraTime));
                view.ApplyStageCameraSettings(stage);
                var travel=TrackPathFor(view,initial,Math.Max(0,snapshot.PlacementTime)).At(_cursorTime);
                view.ApplyStageMotion(Value(ServoNames.URDFStageX,initial.RobotX*100,snapshot.PlacementTime)/100+travel.X,
                    Value(ServoNames.URDFStageY,initial.RobotY*100,snapshot.PlacementTime)/100+travel.Y,
                    Value(ServoNames.URDFStageHeading,initial.HeadingDegrees,snapshot.PlacementTime));
            }
            catch(Exception ex){try{RestoreSceneViews(new[]{rollback});}catch{}ShowStatus("Sequence background: "+ex.Message);}
        });
    }
    private TrackForwardPath TrackPathFor(RobotHeadView view,UrdfStageSettings initial,double start)
    {
        var framingOrigin=_urdfTimelineBaselines.TryGetValue(view,out var storedFraming)?storedFraming:view.CaptureCurrentFraming();
        var context=(start,initial.HeadingDegrees,framingOrigin.SpinDegrees,framingOrigin.RotateDegrees,view.CasterTurnRadius,view.CasterTrail);
        if(_trackPath==null||_trackPathContext!=context)
        {
            _trackPathContext=context;
            SplineCurve Curve(ServoNames servo)=>_rows.First(r=>r.Servo==servo).SplineEnabled?_splineCurveIndex.GetValueOrDefault(servo):null;
            _trackPath=new TrackForwardPath(_doc.Commands,start,initial.HeadingDegrees,Curve(ServoNames.TrackForward),Curve(ServoNames.URDFStageHeading),
                framingOrigin.SpinDegrees,framingOrigin.RotateDegrees,Curve(ServoNames.URDFSpin),Curve(ServoNames.URDFRotate),view.CasterTurnRadius,view.CasterTrail);
        }
        return _trackPath;
    }
}
