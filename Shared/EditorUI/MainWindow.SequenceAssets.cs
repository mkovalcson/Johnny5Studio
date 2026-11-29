using System.IO;
using System.Windows;
using System.Windows.Controls;
namespace ServoAnimator;
public partial class MainWindow
{
    private sealed record SequenceAssetChoice(string Name,string File){public override string ToString()=>Name;}
    private bool _updatingSequenceAssets,_loadingSequenceAsset;
    private string _sequenceAssetRoot;
    private UrdfScene.PreparedGeometry _sequencePreparedRobot;
    private string _sequencePreparedRobotPath;
    private string SequenceRobotPath(string fallback)=>string.IsNullOrWhiteSpace(_doc.UrdfRobotModelFile)?fallback:ResolveSequenceAsset(_doc.UrdfRobotModelFile);
    private string ResolveSequenceAsset(string reference)
    {
        if(!ConfigPathService.TryResolve(ConfigRoot,reference,out var path)||!File.Exists(path))throw new FileNotFoundException("Sequence asset is missing: "+reference);
        return path;
    }
    private BackdropCommand SequenceBackgroundOverride(BackdropCommand preset,UrdfFraming frame)
    {
        if(string.IsNullOrWhiteSpace(_doc.UrdfSceneryModelFile))return preset;
        var result=preset==null?new BackdropCommand{Background=_urdfConfig.Presentation.Clone(),Framing=frame}:BackdropCommand.Read(preset.ToJson());
        result.Background.BackgroundMode=UrdfBackgroundMode.Urdf3D;result.Background.Stage??=new();
        result.Background.Stage.ModelFile=ResolveSequenceAsset(_doc.UrdfSceneryModelFile);return result;
    }
    private BackdropCommand StartingSequenceSetup(UrdfFraming frame=null)
    {
        var result=_doc.UrdfSequenceSetup==null
            ?SequenceBackgroundOverride(_sequenceBackground==null?new BackdropCommand{Background=_urdfConfig.Presentation.Clone()}:BackdropCommand.Read(_sequenceBackground.ToJson()),frame)
            :BackdropCommand.Read(_doc.UrdfSequenceSetup.ToJson());
        var baseline=frame??(ReferenceEquals(_backdropDocument,_doc)?_backdropTimeline.GetValueOrDefault(ApiUrdfView)?.Before:null)??ApiUrdfView?.CaptureCurrentFraming();
        result.Framing??=baseline?.Clone()??new();return result;
    }
    private void RefreshSequenceAssetPickers()
    {
        if(SequenceRobotPicker==null||_doc==null||_loadingSequenceAsset)return;
        _updatingSequenceAssets=true;
        try
        {
            if(_sequenceAssetRoot!=ConfigRoot)
            {
                _sequenceAssetRoot=ConfigRoot;
                SequenceRobotPicker.ItemsSource=new[]{new SequenceAssetChoice("Use editor model","")}.Concat(ModelLocations.ListRobots(ConfigRoot).Select(m=>new SequenceAssetChoice(m.Name,m.File))).ToArray();
            }
            var setup=StartingSequenceSetup();
            bool inherited=_doc.UrdfSequenceSetup==null&&string.IsNullOrWhiteSpace(_doc.UrdfSceneryModelFile)&&string.IsNullOrWhiteSpace(_doc.UrdfBackgroundFile);
            SequenceBackgroundTypePicker.SelectedIndex=inherited?0:setup.Background.BackgroundMode switch {UrdfBackgroundMode.Urdf3D=>1,UrdfBackgroundMode.Image=>2,UrdfBackgroundMode.MovingImage=>3,UrdfBackgroundMode.Color=>4,_=>5};
            string reference="";
            IEnumerable<SequenceAssetChoice> choices;
            if(SequenceBackgroundTypePicker.SelectedIndex==1)
            {
                string folder=ModelLocations.Folder(ConfigRoot,true);
                choices=(Directory.Exists(folder)?Directory.EnumerateFiles(folder,"*.urdf",new EnumerationOptions{RecurseSubdirectories=true,IgnoreInaccessible=true,AttributesToSkip=FileAttributes.ReparsePoint}):Enumerable.Empty<string>())
                    .OrderBy(f=>f).Select(f=>new SequenceAssetChoice(Path.GetRelativePath(folder,f).Replace('\\','/').Replace(".urdf",""),f));
                reference=setup.Background.Stage?.ModelFile??"";
            }
            else if(SequenceBackgroundTypePicker.SelectedIndex is 2 or 3)
            {
                string folder=Path.Combine(ConfigRoot,UrdfPresentationSettings.ImageFolder);
                choices=(Directory.Exists(folder)?Directory.EnumerateFiles(folder,"*",SearchOption.AllDirectories):Enumerable.Empty<string>())
                    .Where(f=>new[]{".png",".jpg",".jpeg",".bmp",".gif",".webp",".tif",".tiff"}.Contains(Path.GetExtension(f).ToLowerInvariant()))
                    .OrderBy(f=>f).Select(f=>new SequenceAssetChoice(Path.GetFileNameWithoutExtension(f),f));
                reference=setup.Background.BackgroundImage;
            }
            else choices=Array.Empty<SequenceAssetChoice>();
            SequenceBackgroundPicker.ItemsSource=choices.ToArray();
            void Select(ComboBox picker,string stored)
            {
                var options=((IEnumerable<SequenceAssetChoice>)picker.ItemsSource).ToList();
                var selected=options.FirstOrDefault(c=>stored.Length==0?c.File.Length==0:PathsEqual(c.File,ConfigPathService.Resolve(ConfigRoot,stored)));
                if(selected==null&&stored.Length>0){selected=new(Path.GetFileNameWithoutExtension(stored)+" (unavailable)",stored);options.Add(selected);picker.ItemsSource=options;}
                picker.SelectedItem=selected;
            }
            Select(SequenceRobotPicker,_doc.UrdfRobotModelFile??"");Select(SequenceBackgroundPicker,reference);
            SequenceBackgroundPicker.Visibility=SequenceBackgroundTypePicker.SelectedIndex is 1 or 2 or 3?Visibility.Visible:Visibility.Collapsed;
            SequenceRobotPicker.IsEnabled=SequenceBackgroundPicker.IsEnabled=SequenceBackgroundTypePicker.IsEnabled=!IsRunning&&!RecordingController&&!_meetingActive;
        }
        catch(Exception ex){ShowStatus("Sequence setup: "+ex.Message);}
        finally{_updatingSequenceAssets=false;}
    }
    private void SequenceBackgroundType_SelectionChanged(object sender,SelectionChangedEventArgs e)
    {
        if(_updatingSequenceAssets||_loadingSequenceAsset||!CanEditBackground())return;
        try
        {
        int index=SequenceBackgroundTypePicker.SelectedIndex;
        if(index==0){SetSequenceStartingSetup(null);return;}
        var setup=StartingSequenceSetup();
        setup.Background.BackgroundMode=index switch{1=>UrdfBackgroundMode.Urdf3D,2=>UrdfBackgroundMode.Image,3=>UrdfBackgroundMode.MovingImage,4=>UrdfBackgroundMode.Color,_=>UrdfBackgroundMode.Studio};
        if(index is 2 or 3 && string.IsNullOrWhiteSpace(setup.Background.BackgroundImage))
        {
            var pick=new Microsoft.Win32.OpenFileDialog{Title="Choose 2D backdrop",Filter="Images|*.png;*.jpg;*.jpeg;*.bmp;*.gif;*.webp;*.tif;*.tiff"};
            if(pick.ShowDialog(this)!=true){RefreshSequenceAssetPickers();return;}
            setup.Background.BackgroundImage=UrdfPresentationSettings.ImportImage(ConfigRoot,pick.FileName);
        }
        if(index==1 && (string.IsNullOrWhiteSpace(setup.Background.Stage?.ModelFile)||!File.Exists(ConfigPathService.Resolve(ConfigRoot,setup.Background.Stage.ModelFile))))
        {
            string file=UrdfBackdropBrowser.Choose(this,ConfigRoot);if(file==null){RefreshSequenceAssetPickers();return;}
            setup.Background.Stage??=new();setup.Background.Stage.ModelFile=ConfigPathService.Reference(ConfigRoot,file);
        }
        SetSequenceStartingSetup(setup);
        }
        catch(Exception ex){ShowStatus("Could not change starting background: "+ex.Message);RefreshSequenceAssetPickers();}
    }
    private async void SequenceAsset_SelectionChanged(object sender,SelectionChangedEventArgs e)
    {
        if(_updatingSequenceAssets||_loadingSequenceAsset||sender is not ComboBox picker||picker.SelectedItem is not SequenceAssetChoice choice)return;
        if(!CanEditBackground()){RefreshSequenceAssetPickers();return;}
        if(picker!=SequenceRobotPicker)
        {
            try
            {
            var setup=StartingSequenceSetup();string reference=ConfigPathService.Reference(ConfigRoot,choice.File);
            if(setup.Background.BackgroundMode==UrdfBackgroundMode.Urdf3D)setup.Background.Stage.ModelFile=reference;
            else setup.Background.BackgroundImage=reference;
            SetSequenceStartingSetup(setup);
            }
            catch(Exception ex){ShowStatus("Could not change starting background: "+ex.Message);RefreshSequenceAssetPickers();}
            return;
        }
        string modelReference=ConfigPathService.Reference(ConfigRoot,choice.File);
        if(string.Equals(_doc.UrdfRobotModelFile??"",modelReference??"",StringComparison.OrdinalIgnoreCase))return;
        var document=_doc;_loadingSequenceAsset=true;RefreshSequenceAssetPickers();
        using var loading=ShowRobotModelLoading(choice.File);
        try
        {
            if(_urdfConfigWindow!=null)throw new InvalidOperationException("Close URDF Model Configuration before switching models.");
            if(UnsavedUrdfConfiguration()!=null)throw new InvalidOperationException("Save the current URDF model settings before switching models.");
            SequenceRobotPicker.IsEnabled=SequenceBackgroundPicker.IsEnabled=SequenceBackgroundTypePicker.IsEnabled=false;
            if(choice.File.Length>0)
            {
                string path=ResolveSequenceAsset(modelReference);
                _sequencePreparedRobot=await Task.Run(()=>UrdfScene.PrepareGeometry(path,true,CancellationToken.None));_sequencePreparedRobotPath=path;
                if(!ReferenceEquals(document,_doc)||IsRunning||RecordingController||_meetingActive)return;
            }
            SetSequenceAsset(modelReference,true);ShowStatus("Robot model: "+choice.Name+". Save the sequence to keep this choice.");
        }
        catch(Exception ex){ShowStatus("Could not change robot model: "+ex.Message);}
        finally{_sequencePreparedRobot=null;_sequencePreparedRobotPath=null;_loadingSequenceAsset=false;RefreshSequenceAssetPickers();}
    }
    private void SetSequenceStartingSetup(BackdropCommand setup)
    {
        setup?.Validate(ConfigRoot);PushUndo("Change sequence starting setup");
        _doc.UrdfSequenceSetup=setup==null?null:BackdropCommand.Read(setup.ToJson());
        _doc.UrdfSceneryModelFile="";_doc.UrdfBackgroundFile="";_sequenceBackgroundFile=null;
        _propPlayback.Clear();RefreshAfterEdit();
    }
    private void SetSequenceAsset(string reference,bool robot)
    {
        if(!robot){var setup=StartingSequenceSetup();setup.Background.BackgroundMode=UrdfBackgroundMode.Urdf3D;setup.Background.Stage??=new();setup.Background.Stage.ModelFile=reference;SetSequenceStartingSetup(setup);return;}
        PushUndo("Change sequence robot model");_doc.UrdfRobotModelFile=reference??"";_propPlayback.Clear();RefreshAfterEdit();
    }
}
