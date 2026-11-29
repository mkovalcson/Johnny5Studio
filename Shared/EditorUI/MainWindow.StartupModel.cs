namespace ServoAnimator;
public partial class MainWindow
{
    // Model preparation must wait through document loading and any recovery dialog.
    private readonly TaskCompletionSource<bool> _startupDocumentReady=new(TaskCreationOptions.RunContinuationsAsynchronously);
    private async Task<RobotHeadView.StartupModelSelection> ResolveStartupModelAsync()
    {
        await _startupDocumentReady.Task;
        return ChooseStartupModel(ConfigRoot,_doc);
    }
    private static RobotHeadView.StartupModelSelection ChooseStartupModel(string root,AnimationDocument document)
    {
        var settings=UrdfModelSettings.Load(root);
        string reference=document?.UrdfRobotModelFile;
        string path=string.IsNullOrWhiteSpace(reference)?settings.SelectedFile:ConfigPathService.Resolve(root,reference);
        if(!System.IO.File.Exists(path))throw new System.IO.FileNotFoundException("The sequence robot model is missing.",path);
        return new(root,path);
    }
}
