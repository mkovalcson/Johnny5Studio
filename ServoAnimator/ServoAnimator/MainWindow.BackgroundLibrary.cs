using System.IO;
using System.Windows;

namespace ServoAnimator;

public partial class MainWindow
{
    private BackdropCommand _sequenceBackground;
    private string _sequenceBackgroundFile;
    private int _sequenceBackgroundRevision;
    private sealed record SceneViewState(RobotHeadView View, string Path, UrdfScene Model, UrdfFraming Frame, UrdfPresentationSettings TimelineBackground, UrdfStageSettings Stage = null);
    private readonly Dictionary<RobotHeadView, SceneViewState> _sequenceModelBaselines = new();
    private List<SceneViewState> CaptureSceneViews()
    {
        var states = new List<SceneViewState>();
        ForEachHeadView(v => states.Add(new(v, v.LoadedModelFile, v.CurrentModelScene, v.CaptureCurrentFraming(), v.CaptureTimelineBackground(), v.CaptureStage())));
        return states;
    }
    private void RestoreSceneViews(IEnumerable<SceneViewState> states)
    {
        foreach (var state in states)
        {
            if (state.Model != null && !ReferenceEquals(state.View.CurrentModelScene, state.Model))
                state.View.InstallModel(state.Path, state.Model, state.Frame);
            state.View.SetTimelineBackground(state.TimelineBackground); state.View.ApplyFraming(state.Frame);
            if (state.Stage != null)
            {
                state.View.ApplyStageCameraSettings(state.Stage);
                state.View.ApplyStageMotion(state.Stage.RobotX, state.Stage.RobotY, state.Stage.HeadingDegrees);
            }
        }
    }
    private bool CanEditBackground()
    {
        if (!_meetingActive && !RecordingController && !IsRunning) return true;
        ShowStatus("Stop playback, recording or Meeting before changing scenes."); return false;
    }
    private BackdropCommand CurrentBackground()
    {
        var view = ApiUrdfView;
        var background = view?.CaptureBackground() ?? _urdfConfig.Presentation.Clone();
        if (view?.CaptureStage() is UrdfStageSettings stage) background.Stage = stage;
        return new() { Background = background, Framing = view?.CaptureCurrentFraming() };
    }
    private string CurrentRobotModel => ApiUrdfView?.LoadedModelFile ?? UrdfModelSettings.Load(ConfigRoot).SelectedFile;
    private string UnsavedUrdfConfiguration()
    {
        int separator = _savedConfigurationFingerprint?.IndexOf('\n') ?? -1;
        if (separator < 0) return null;
        string current = System.Text.Json.JsonSerializer.Serialize(_urdfConfig);
        return _savedConfigurationFingerprint[(separator + 1)..] == current ? null : current;
    }

    private void MarkUrdfConfigurationSaved(string fingerprint)
    {
        int separator = _savedConfigurationFingerprint?.IndexOf('\n') ?? -1;
        if (separator < 0) return;
        _savedConfigurationFingerprint = _savedConfigurationFingerprint[..(separator + 1)] + fingerprint;
        UpdateDocumentStatusIndicators();
    }

    private void ApplyLibraryScene(BackgroundLibraryItem item, UrdfScene.PreparedGeometry preparedGeometry = null,
        string discardUrdfFingerprint = null)
    {
        item = new BackgroundLibraryItem { Name=item.Name,FileName=item.FileName,Settings=item.Settings,RobotModelFile=CurrentRobotModel };
        item.Settings.Validate(ConfigRoot);
        if (string.IsNullOrWhiteSpace(item.RobotModelFile) || !File.Exists(item.RobotModelFile))
            throw new InvalidDataException("Choose an existing robot URDF model for the scene.");
        string path = Path.GetFullPath(item.RobotModelFile);
        var settings = UrdfModelSettings.Load(ConfigRoot);
        bool switching = !string.Equals(settings.SelectedFile, path, StringComparison.OrdinalIgnoreCase);
        if (switching && _urdfConfigWindow != null)
            throw new InvalidOperationException("Close URDF Configuration before changing the robot model.");
        if (switching && UnsavedUrdfConfiguration() is { } unsaved && unsaved != discardUrdfFingerprint)
            throw new InvalidOperationException("Save or undo the current URDF configuration changes before changing models.");
        var incoming = switching ? ConfigurationStore.LoadUrdf(ConfigRoot, path) : _urdfConfig;
        var before = CaptureSceneViews();
        // Parse every required scene before altering either viewport.
        var prepared = before.Select(s => (State: s, Model: string.Equals(s.Path, path, StringComparison.OrdinalIgnoreCase) ? s.Model : preparedGeometry == null ? UrdfScene.Load(path) : UrdfScene.LoadPrepared(preparedGeometry, deferTreads: false))).ToArray();
        foreach (var s in before) s.View.PrepareBackdrop(item.Settings.Background);
        var previous = UrdfConfiguration.CreateDefault(settings.SelectedFile);
        previous.CopyFrom(_urdfConfig);
        try
        {
            foreach (var p in prepared)
            {
                var frame = item.Settings.Framing ?? p.State.Frame;
                if (!ReferenceEquals(p.Model, p.State.Model)) p.State.View.InstallModel(path, p.Model, frame);
                p.State.View.SetTimelineBackground(item.Settings.Background); p.State.View.ApplyFraming(frame);
            }
            foreach (var old in before) if (!string.IsNullOrWhiteSpace(old.Path)) settings.Framing[old.Path] = old.Frame;
            settings.ModelFile = path; settings.ActiveSceneFile = item.FileName ?? "";
            settings.Framing[path] = ApiUrdfView?.CaptureCurrentFraming() ?? item.Settings.Framing ?? new();
            if (!switching)
            {
                incoming.Presentation = item.Settings.Background.Clone();
                ConfigurationStore.SaveUrdfModel(incoming, ConfigurationStore.UrdfConfigPath(ConfigRoot, path), ConfigRoot, path);
            }
            settings.Save(ConfigRoot);
            if (switching) _urdfConfig.CopyFrom(incoming);
            _urdfConfig.Presentation = item.Settings.Background.Clone();
            ApplyUrdfConfigurationToViews();
            ConfigureUrdfConfigWatcher();
            if (switching)
                MarkUrdfConfigurationSaved(System.Text.Json.JsonSerializer.Serialize(_urdfConfig));
            foreach (var p in prepared)
            {
                p.State.View.SetTimelineBackground(null); p.State.View.ApplyFraming(item.Settings.Framing ?? p.State.Frame); p.State.View.RememberSavedFraming();
            }
            _sequenceModelBaselines.Clear(); _timelineSceneModels.Clear(); _backdropTimeline.Clear(); _urdfTimelineBaselines.Clear();
            ResetControllerMotion(); _controllerPreview.Clear(); ClearCollisionCommandWarnings(); PushHeadPose();
        }
        catch { _urdfConfig.CopyFrom(previous); RestoreSceneViews(before); throw; }
    }
    private void ApplyLibraryBackground(BackgroundLibraryItem item)
    {
        var current = CurrentBackground();
        var scenery = BackgroundLibrary.SceneryOnly(item.Settings);
        // Preserve the robot's room position as well as its camera framing.
        if (current.Background.Stage != null && scenery.Background.Stage != null)
        {
            scenery.Background.Stage.RobotX = current.Background.Stage.RobotX;
            scenery.Background.Stage.RobotY = current.Background.Stage.RobotY;
            scenery.Background.Stage.HeadingDegrees = current.Background.Stage.HeadingDegrees;
        }
        scenery.Framing = current.Framing; scenery.Background.Stage ??= new();
        scenery.Background.Stage.RobotFraming = current.Framing;
        ApplyLibraryScene(new() { Name = item.Name, Settings = scenery, RobotModelFile = CurrentRobotModel });
        ShowStatus($"Loaded background: {item.Name}. Robot model and framing preserved.");
    }
    private void LibraryProps_Click(object sender, RoutedEventArgs e)
    {
        try { new UrdfPropLibraryWindow(ConfigRoot, null) { Owner = this }.ShowDialog(); }
        catch (Exception ex) { ShowStatus("Prop library: " + ex.Message); }
    }
    private void LibraryBackgrounds_Click(object sender, RoutedEventArgs e) => OpenSceneLibrary(false);
    private void LibraryScenes_Click(object sender, RoutedEventArgs e) => OpenSceneLibrary(true);
    private void OpenSceneLibrary(bool scenes)
    {
        if (!CanEditBackground()) return;
        try
        {
            var window = new BackgroundLibraryWindow(ConfigRoot, CurrentBackground(), scenes: scenes, robotModel: CurrentRobotModel) { Owner = this };
            if (window.ShowDialog() == true && window.Selected != null)
            {
                var apply = new SceneApplyOptions();
                if (scenes)
                {
                    var scope = new SceneApplyOptionsWindow(window.Selected.Name) { Owner=this };
                    if (scope.ShowDialog()!=true) return;
                    apply=scope.Result;
                }
                SetSequenceStartingSetup(SceneSettings.Merge(StartingSequenceSetup(),window.Selected.Settings,apply));
                ShowStatus("Starting setup updated. Save the sequence to keep this choice.");
            }
            _sequenceBackgroundFile = null;
        }
        catch (Exception ex) { ShowStatus("Scene/background library: " + ex.Message); }
    }
    private void AssignSequenceScene(BackgroundLibraryItem item)
    {
        SetSequenceStartingSetup(item==null?null:SceneSettings.Merge(StartingSequenceSetup(),item.Settings,new SceneApplyOptions()));
    }
    private async void SequenceBackground_Click(object sender,RoutedEventArgs e)
    {
        if(!CanEditBackground())return;
        try
        {
            RefreshSequenceBackground();
            var window=new SequenceSetupWindow(ConfigRoot,StartingSequenceSetup(ApiUrdfView?.CaptureCurrentFraming()),_doc.UrdfRobotModelFile??"") {Owner=this};
            if(window.ShowDialog()==true)await ApplySequenceSetupAsync(window.Result,window.RobotModelFile);
        }
        catch(Exception ex){ShowStatus("Sequence setup: "+ex.Message);}
    }
    private void RestoreSequenceModels()
    {
        RestoreSceneViews(_sequenceModelBaselines.Values); _sequenceModelBaselines.Clear();
    }
    private void RefreshSequenceBackground()
    {
        if (ApiUrdfView?.StartupPreviewPending == true) return;
        string file = _doc.UrdfBackgroundFile ?? "";
        if (_sequenceBackgroundFile != file)
        {
            RestoreSequenceModels();
            _sequenceBackgroundFile = file; _sequenceBackground = null; _trackPath = null; _sequenceBackgroundRevision++;
            if (file.Length > 0)
            {
                try
                {
                    var item = BackgroundLibrary.Read(ConfigRoot, file);
                    _sequenceBackground = item.Settings;
                   
                }
                catch (Exception ex) { ShowStatus("Sequence scene could not be loaded: " + ex.Message); }
            }
        }
        // Existing saved scenes contribute staging only. The sequence owns its robot model.
    }
}
