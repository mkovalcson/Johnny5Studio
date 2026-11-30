using System.IO;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media.Media3D;

namespace ServoAnimator;

public sealed partial class RobotHeadView
{
    private readonly Dictionary<string, (string Path, string Color, Model3DGroup Model)> _timelinePropModels = new(StringComparer.OrdinalIgnoreCase);
    private Model3DGroup _timelineProps;
    private Point3D? _propEditorCameraTarget;
    private string _propRoot;
    internal string PropRoot => PresentationRootOverride ?? (_propRoot ??= FolderSettings.Load()?.ConfigFolderOrDefault ?? AppContext.BaseDirectory);
    internal Matrix3D PropRoomTransform()
    {
        if (_stageModel != null && _stage != null)
        {
            var transform=Matrix3D.Identity;transform.Translate(new(0,0,_stageFloor));transform.Append(_stageModel.Transform.Value);return transform;
        }
        var result=Matrix3D.Identity;result.Translate((Vector3D)_stageRobotAnchor);return result;
    }
    internal Matrix3D PropHandTransform(UrdfPropAnchor anchor)
    {
        if (_scene == null) throw new InvalidOperationException("Load a robot model first.");
        string link=anchor==UrdfPropAnchor.LeftHand?"body_seg_hand_left_link":"body_seg_hand_right_link";
        if (!_scene.TryTransformLinkPoint(link,new(),out var p) ||
            !_scene.TryTransformLinkPoint(link,new(1,0,0),out var x) ||
            !_scene.TryTransformLinkPoint(link,new(0,1,0),out var y) ||
            !_scene.TryTransformLinkPoint(link,new(0,0,1),out var z))
            throw new InvalidOperationException("This robot model does not have the selected hand.");
        Vector3D vx=x-p,vy=y-p,vz=z-p;
        var matrix=new Matrix3D(vx.X,vx.Y,vx.Z,0,vy.X,vy.Y,vy.Z,0,vz.X,vz.Y,vz.Z,0,p.X,p.Y,p.Z,1);
        matrix.Append(_presentationModel.Transform.Value);
        var inverse=PropRoomTransform();inverse.Invert();matrix.Append(inverse);return matrix;
    }
    // Ink sampling places every prop dozens of times a frame. Finding the file (path checks) and its .prop.json
    // floor default are file reads, so each answer is kept for a second; edits on disk show up after that.
    private readonly Dictionary<UrdfPropPlacement,(long Stamp,string File)> _propFiles=new();
    private readonly Dictionary<UrdfPropPlacement,(long Stamp,Matrix3D Placement)> _propPlacements=new();
    private string _propLookupRoot;
    private bool PropLookupCurrent(long stamp)=>System.Diagnostics.Stopwatch.GetTimestamp()-stamp<System.Diagnostics.Stopwatch.Frequency;
    private void PropLookupRoot()
    {
        var root=PropRoot;
        if(root==_propLookupRoot)return;
        _propFiles.Clear();_propPlacements.Clear();_propLookupRoot=root;
    }
    internal string ResolveProp(UrdfPropPlacement placement)
    {
        PropLookupRoot();
        if(_propFiles.TryGetValue(placement,out var known)&&PropLookupCurrent(known.Stamp))return known.File;
        string file=placement.Resolve(_propLookupRoot);   // a missing file throws every time and is not kept
        if(_propFiles.Count>=256)_propFiles.Clear();
        _propFiles[placement]=(System.Diagnostics.Stopwatch.GetTimestamp(),file);return file;
    }
    internal Matrix3D PropPlacement(UrdfPropPlacement placement)
    {
        PropLookupRoot();
        if(_propPlacements.TryGetValue(placement,out var known)&&PropLookupCurrent(known.Stamp))return known.Placement;
        var model=PropModel(placement);
        var result=UrdfStagePropModels.FloorPlacement(placement, model.Bounds, PropRoot).Value;
        if(_propPlacements.Count>=256)_propPlacements.Clear();
        _propPlacements[placement]=(System.Diagnostics.Stopwatch.GetTimestamp(),result);return result;
    }
    internal Matrix3D PropFloorTransform(UrdfPropPlacement placement, Matrix3D transform)
    {
        var bounds=PropModel(placement).Bounds;
        double bottom=placement.FloorContactZ.HasValue?transform.Transform(new Point3D(0,0,placement.FloorContactZ.Value)).Z:new MatrixTransform3D(transform).TransformBounds(bounds).Z;
        transform.OffsetZ-=bottom;return transform;
    }
    private Model3DGroup PropModel(UrdfPropPlacement placement)
    {
        string path=ResolveProp(placement);
        // One immutable asset per file per view; instances have independent transforms and VR node IDs.
        if (!_propAssets.TryGetValue(path,out var model)) _propAssets[path]=model=UrdfScene.Load(path,optimizeExterior:false).RootModel;
        return model;
    }
    private readonly Dictionary<string,Model3DGroup> _propAssets=new(StringComparer.OrdinalIgnoreCase);
    internal void ApplyPropFrames(IReadOnlyList<UrdfPropFrame> frames)
    {
        if (_sceneLightingRoot==null)return;
        _timelineProps??=new();
        if(frames.Count==0)
        {
            _sceneLightingRoot.Children.Remove(_timelineProps);_timelineProps.Children.Clear();_timelinePropModels.Clear();return;
        }
        if(!_sceneLightingRoot.Children.Contains(_timelineProps))_sceneLightingRoot.Children.Add(_timelineProps);
        var ids=frames.Select(f=>f.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach(var stale in _timelinePropModels.Keys.Where(k=>!ids.Contains(k)).ToArray())
        { _timelineProps.Children.Remove(_timelinePropModels[stale].Model);_timelinePropModels.Remove(stale); }
        foreach(var frame in frames)
        {
            string file=ResolveProp(frame.Placement);
            string path=file; // Keep the resolvable URDF path separate from the material cache key.
            if(!_timelinePropModels.TryGetValue(frame.Id,out var item)||item.Path!=path||item.Color!=frame.Placement.Color)
            {
                if(item.Model!=null)_timelineProps.Children.Remove(item.Model);
                var copy=PropModel(frame.Placement).CloneCurrentValue();
                if(UrdfWhiteboardMarkers.Marker(file) is {} marker)UrdfWhiteboardMarkers.Paint(copy,UrdfWhiteboardMarkers.ColorFor(frame.Placement,marker));
                var model=new Model3DGroup();model.Children.Add(copy);
                _timelinePropModels[frame.Id]=item=(path,frame.Placement.Color,model);_timelineProps.Children.Add(model);
            }
            var transform=frame.Transform;transform.Append(PropRoomTransform());
            if(item.Model.Transform.Value!=transform)item.Model.Transform=new MatrixTransform3D(transform);
        }

    }
    internal void ResetTimelineProps(){ApplyPropFrames(Array.Empty<UrdfPropFrame>());ApplyInk(Array.Empty<UrdfInkStroke>());_propAssets.Clear();_propFiles.Clear();_propPlacements.Clear();_propRoot=null;}
    internal Matrix3D? PropRenderedTransform(string id)=>_timelinePropModels.TryGetValue(id,out var item)?item.Model.Transform.Value:null;
    internal Matrix3D SamplePropHand(UrdfPropAnchor anchor, IEnumerable<ServoStateRow> body, UrdfFraming frame, UrdfStageSettings stage, string modelFile = null)
    {
        var positions=_bodyPositions.ToArray();
        var originalScene=_scene;var originalConfig=_urdfConfiguration;var originalAnchor=_stageRobotAnchor;var originalCentre=_modelRotateCenter;
        bool suppressed=_suppressCollisionRefresh;_suppressCollisionRefresh=true;
        try
        {
            if(!string.IsNullOrWhiteSpace(modelFile)&&!string.Equals(modelFile,LoadedModelFile,StringComparison.OrdinalIgnoreCase))
            {
                _scene=UrdfScene.Load(modelFile);_urdfConfiguration=ConfigurationStore.LoadUrdf(PropRoot,modelFile);
                var bounds=_scene.RootModel.Bounds;double floor=_scene.RestTrackFloor??bounds.Z;
                _stageRobotAnchor=new(bounds.X+bounds.SizeX/2,bounds.Y+bounds.SizeY/2,floor);
                _modelRotateCenter=new(bounds.X+bounds.SizeX,bounds.Y+bounds.SizeY/2,bounds.Z+bounds.SizeZ/2);
            }
            ApplyBodyPose(body);
            var result=PropHandTransform(anchor);
            // Remove the live room/presentation mapping, leaving the articulated hand in model coordinates.
            result.Append(PropRoomTransform());var inverse=_presentationModel.Transform.Value;inverse.Invert();result.Append(inverse);
            var transform=new Transform3DGroup();
            transform.Children.Add(new RotateTransform3D(new AxisAngleRotation3D(new Vector3D(0,0,1),frame.SpinDegrees%360),NeckBaseScreenAnchor));
            transform.Children.Add(new RotateTransform3D(new AxisAngleRotation3D(new Vector3D(1,0,0),-frame.RotateDegrees),_modelRotateCenter));
            if(stage!=null)transform.Children.Add(new RotateTransform3D(new AxisAngleRotation3D(new Vector3D(0,0,1),stage.HeadingDegrees),_stageRobotAnchor));
            transform.Children.Add(new TranslateTransform3D((stage?.RobotX??0)-_stageRobotAnchor.X,(stage?.RobotY??0)-_stageRobotAnchor.Y,-_stageRobotAnchor.Z));
            result.Append(transform.Value);return result;
        }
        finally
        {
            _scene=originalScene;_urdfConfiguration=originalConfig;_stageRobotAnchor=originalAnchor;_modelRotateCenter=originalCentre;
            foreach(var pair in positions.Where(p=>!BodyControlCatalog.IsGang(p.Key)))ApplyBodyControl(pair.Key,pair.Value);
            _suppressCollisionRefresh=suppressed;
        }
    }
    internal void FocusProp(UrdfPropFrame prop)
    {
        var bounds=PropModel(prop.Placement).Bounds;var centre=new Point3D(bounds.X+bounds.SizeX/2,bounds.Y+bounds.SizeY/2,bounds.Z+bounds.SizeZ/2);
        var transform=prop.Transform;transform.Append(PropRoomTransform());_propEditorCameraTarget=transform.Transform(centre);
        _cameraDistance=Math.Max(.25,Math.Max(bounds.SizeX,Math.Max(bounds.SizeY,bounds.SizeZ))*2.5*prop.Placement.Scale);UpdateCamera();
    }
    internal void ResetPropCamera(){_propEditorCameraTarget=null;RestoreOpeningCamera();UpdateCamera();}
    internal void EnablePropDragging(Action<Vector3D> move)
    {
        Point? last=null;
        PreviewMouseLeftButtonDown+=(_,e)=>{if(Keyboard.Modifiers.HasFlag(ModifierKeys.Shift)){last=e.GetPosition(this);CaptureMouse();e.Handled=true;}};
        PreviewMouseMove+=(_,e)=>
        {
            if(last==null)return;var p=e.GetPosition(this);var delta=p-last.Value;last=p;
            var forward=_camera.LookDirection;forward.Normalize();var right=Vector3D.CrossProduct(forward,_camera.UpDirection);right.Normalize();
            var up=Vector3D.CrossProduct(right,forward);up.Normalize();
            double scale=2*_camera.LookDirection.Length*Math.Tan(_camera.FieldOfView*Math.PI/360)/Math.Max(1,ActualWidth);
            var movement=(right*delta.X-up*delta.Y)*scale;var inverse=PropRoomTransform();inverse.Invert();move(inverse.Transform(movement));e.Handled=true;
        };
        PreviewMouseLeftButtonUp+=(_,e)=>{if(last!=null){last=null;ReleaseMouseCapture();e.Handled=true;}};
    }
}
