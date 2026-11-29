using System.Diagnostics;
using System.IO;
using System.Windows.Threading;
using System.Windows.Media.Media3D;
using System.Xml.Linq;

namespace ServoAnimator;

public sealed partial class RobotHeadView
{
    [ThreadStatic]
    private static bool _deferConstructionLoad;

    // Only the normal editor viewports opt in. Explicit preview/model loads stay synchronous.
    internal static void InitializeForStartup(Action initialize)
    {
        bool previous = _deferConstructionLoad;
        _deferConstructionLoad = true;
        try { initialize(); }
        finally { _deferConstructionLoad = previous; }
    }

    internal sealed record StartupModelSelection(string Root,string File);
    internal Func<Task<StartupModelSelection>> StartupModelResolver { get; set; }
    internal bool StartupRobotPending { get; private set; }
    internal string StartupRobotModelFile { get; private set; }
    internal bool StartupPreviewPending => StartupRobotPending || _startupSceneryPending;
    internal event Action StartupRobotLoaded;
    internal event Action StartupPreviewReady;
    private bool _startupSceneryPending;
    private CancellationTokenSource _startupPreviewLoad;

    internal void CancelStartupPreview()
    {
        _startupPreviewLoad?.Cancel();
        StartupRobotPending = false;
        _startupSceneryPending = false;
    }

    internal async Task ResumeStartupPreviewIfEmptyAsync()
    {
        if (_scene != null) return;
        _startupPreviewLoad = null;
        StartupRobotPending = true;
        await LoadStartupPreviewAsync();
    }

    internal Task<StartupModelSelection> ResolveStartupModelSelectionAsync()
    {
        if(StartupModelResolver!=null)return StartupModelResolver();
        string root=FolderSettings.Load()?.ConfigFolderOrDefault??AppContext.BaseDirectory;
        return Task.FromResult(new StartupModelSelection(root,UrdfModelSettings.Load(root).SelectedFile));
    }

    private async Task LoadStartupPreviewAsync()
    {
        if (_startupPreviewLoad != null || !StartupRobotPending) return;
        using var load = new CancellationTokenSource();
        _startupPreviewLoad = load;
        var token = load.Token;
        _status.Text = "Loading robot\u2026";

        // Let Loaded handlers restore the editor and render the placeholder first.
        await System.Windows.Threading.Dispatcher.Yield(DispatcherPriority.Background);
        try
        {
            if (!StartupRobotPending) return;
            StartupModelSelection selection = null;
            UrdfScene.PreparedGeometry prepared = null;
            while(true)
            {
                selection = await ResolveStartupModelSelectionAsync();
                if (token.IsCancellationRequested || !StartupRobotPending || Dispatcher.HasShutdownStarted) return;
                StartupRobotModelFile = selection.File;
                prepared = await Task.Run(() => UrdfScene.PrepareGeometry(selection.File, true, token), token);
                if (token.IsCancellationRequested || !StartupRobotPending || Dispatcher.HasShutdownStarted) return;
                var current = await ResolveStartupModelSelectionAsync();
                if(string.Equals(current.Root,selection.Root,StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(current.File,selection.File,StringComparison.OrdinalIgnoreCase)) break;
                // The document changed during preparation; never install the obsolete model.
            }
            string root=selection.Root,path=selection.File;
            var settings=UrdfModelSettings.Load(root);
            settings.Framing.TryGetValue(path, out var framing);
            var scene = UrdfScene.LoadPrepared(prepared, deferTreads: true);
            _startupSceneryPending = true;
            LoadUrdf(path, scene, framing, startup: true);
            _startupFraming = framing;
            StartupRobotPending = false;
            StartupRobotLoaded?.Invoke();
            CaptureOpeningCameraIfNeeded();

            // Give the static robot a render pass before reading animation or scenery assets.
            await System.Windows.Threading.Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            if (token.IsCancellationRequested || !ReferenceEquals(_scene, scene) || Dispatcher.HasShutdownStarted) return;
            var treads = scene.LoadDeferredTreadsAsync(token);
            try
            {
                var presentation = CaptureBackground();
                if (presentation.BackgroundMode == UrdfBackgroundMode.Urdf3D)
                {
                    string presentationRoot = PresentationRootOverride ?? root;
                    var stage = presentation.Stage ?? new();
                    stage.Validate(presentationRoot);
                    string stageFile = stage.ResolveModelFile(presentationRoot);
                    string propKey = PropKey(presentationRoot, stage);
                    var propFiles = (stage.Props ?? new()).Select(prop => prop.Resolve(presentationRoot))
                        .Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
                    var scenery = await Task.Run(() => (
                        Stage: UrdfScene.PrepareGeometry(stageFile, false, token),
                        Props: propFiles.ToDictionary(file => file, file => UrdfScene.PrepareGeometry(file, false, token),
                            StringComparer.OrdinalIgnoreCase)), token);
                    if (!token.IsCancellationRequested && ReferenceEquals(_scene, scene) && _startupSceneryPending)
                    {
                        var current = CaptureBackground();
                        var currentStage = current.Stage ?? new();
                        string currentRoot = PresentationRootOverride ?? root;
                        if (current.BackgroundMode == UrdfBackgroundMode.Urdf3D &&
                            string.Equals(stageFile, currentStage.ResolveModelFile(currentRoot), StringComparison.OrdinalIgnoreCase) &&
                            string.Equals(propKey, PropKey(currentRoot, currentStage), StringComparison.Ordinal))
                        {
                            _preparedStageScene = UrdfScene.LoadPrepared(scenery.Stage, deferTreads: false);
                            _preparedStageFile = stageFile;
                            _preparedProps = UrdfStagePropModels.Build(stage, presentationRoot,
                                file => UrdfScene.LoadPrepared(scenery.Props[file], deferTreads: false));
                            _preparedPropKey = propKey;
                        }
                    }
                }
            }
            catch (Exception ex) { Debug.WriteLine("Startup scenery preparation: " + ex.Message); }
            finally
            {
                if (!token.IsCancellationRequested && ReferenceEquals(_scene, scene) && _startupSceneryPending)
                {
                    _startupSceneryPending = false;
                    _presentationSignature = null;
                    ApplyPresentation();
                    UrdfRenderLoop.Current.RequestFrame();
                }
            }
            await treads;
            if (!token.IsCancellationRequested && ReferenceEquals(_scene, scene) && !Dispatcher.HasShutdownStarted)
            {
                ApplyConfiguredRenderer();
                StartupPreviewReady?.Invoke();
                UrdfRenderLoop.Current.RequestFrame();
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception ex)
        {
            if (StartupRobotPending)
            {
                _status.Text = "Unable to load URDF model: " + ex.Message;
                _status.Foreground = System.Windows.Media.Brushes.OrangeRed;
            }
            Debug.WriteLine("Startup preview: " + ex.Message);
        }
        finally
        {
            if (ReferenceEquals(_startupPreviewLoad, load))
            {
                _startupPreviewLoad = null;
                StartupRobotPending = false;
                _startupSceneryPending = false;
            }
        }
    }
}

internal sealed partial class UrdfScene
{
    internal sealed record PreparedGeometry(string Path, string Directory, XElement Robot, UrdfExteriorMeshes Exterior,
        Dictionary<string, MeshGeometry3D> Geometry,
        Dictionary<MeshGeometry3D, IReadOnlyList<Rect3D>> CollisionBounds);

    internal static PreparedGeometry PrepareGeometry(string path, bool optimizeExterior, CancellationToken token = default)
    {
        var root = XDocument.Load(path).Root ?? throw new InvalidDataException("URDF has no robot root element.");
        string directory = Path.GetDirectoryName(Path.GetFullPath(path));
        var worker = new UrdfScene { _baseDirectory = directory };
        foreach (var element in root.Elements("link").Elements())
        {
            token.ThrowIfCancellationRequested();
            if (element.Name.LocalName is not ("visual" or "collision") || element.Element("geometry") is not { } geometry)
                continue;
            bool collision = element.Name.LocalName == "collision";
            var mesh = worker.CreateGeometry(geometry);
            if (mesh == null) continue;
            if (!mesh.IsFrozen) mesh.Freeze();
            if (collision && !mesh.Bounds.IsEmpty && !worker._collisionBoundsCache.ContainsKey(mesh))
                worker._collisionBoundsCache[mesh] = BuildCollisionBounds(mesh);
        }
        return new(path, directory, root, optimizeExterior ? UrdfExteriorMeshes.Load(path) : new(),
            worker._geometryCache, worker._collisionBoundsCache);
    }

    internal static UrdfScene LoadPrepared(PreparedGeometry prepared, bool deferTreads)
    {
        var scene = new UrdfScene { _baseDirectory = prepared.Directory, _exteriorMeshes = prepared.Exterior };
        foreach (var mesh in prepared.Geometry) scene._geometryCache.Add(mesh.Key, mesh.Value);
        foreach (var bounds in prepared.CollisionBounds) scene._collisionBoundsCache.Add(bounds.Key, bounds.Value);
        scene.InitializeScene(prepared.Robot, prepared.Path, deferTreads);
        return scene;
    }
}



