namespace ServoAnimator;
public partial class MainWindow
{
    private string _loadingRobotModel;
    private IDisposable ShowRobotModelLoading(string path)
    {
        var previous=_loadingRobotModel;
        _loadingRobotModel=string.IsNullOrWhiteSpace(path)?"editor model":ModelLocations.RobotName(ConfigRoot,path);
        _robotStatusRefresh=0;RefreshRobotControlSummary();
        // Async geometry preparation lets this status paint without a nested message loop.
        return new ModelLoadingScope(this,previous);
    }
    private sealed class ModelLoadingScope(MainWindow window,string previous):IDisposable
    {
        public void Dispose(){window._loadingRobotModel=previous;window._robotStatusRefresh=0;window.RefreshRobotControlSummary();}
    }
    private async Task ApplySequenceSetupAsync(BackdropCommand setup,string robot)
    {
        if(!CanEditBackground())return;
        if(_urdfConfigWindow!=null&&!string.Equals(robot,_doc.UrdfRobotModelFile,StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Close URDF Model Configuration before switching robot models.");
        var document=_doc;
        bool changing=!string.Equals(robot,_doc.UrdfRobotModelFile,StringComparison.OrdinalIgnoreCase);
        if(changing&&UnsavedUrdfConfiguration()!=null)throw new InvalidOperationException("Save the current URDF model settings before switching models.");
        _loadingSequenceAsset=true;
        SequenceRobotPicker.IsEnabled=SequenceBackgroundPicker.IsEnabled=SequenceBackgroundTypePicker.IsEnabled=false;
        using var loading=changing?ShowRobotModelLoading(robot):null;
        try
        {
            if(changing&&!string.IsNullOrWhiteSpace(robot))
            {
                string path=ResolveSequenceAsset(robot);
                _sequencePreparedRobot=await Task.Run(()=>UrdfScene.PrepareGeometry(path,true,CancellationToken.None));_sequencePreparedRobotPath=path;
            }
            if(!ReferenceEquals(document,_doc)||IsRunning||RecordingController||_meetingActive)return;
            setup.Validate(ConfigRoot);PushUndo("Change sequence setup");
            _doc.UrdfRobotModelFile=robot??"";_doc.UrdfSequenceSetup=BackdropCommand.Read(setup.ToJson());
            _doc.UrdfSceneryModelFile="";_doc.UrdfBackgroundFile="";_sequenceBackgroundFile=null;
            _propPlayback.Clear();RefreshAfterEdit();ShowStatus("Sequence setup updated. Save the sequence to keep these settings.");
        }
        finally{_sequencePreparedRobot=null;_sequencePreparedRobotPath=null;_loadingSequenceAsset=false;RefreshSequenceAssetPickers();}
    }
}
