using System.Windows.Media.Media3D;

namespace ServoAnimator;

internal static class UrdfStagePropModels
{
    internal static Model3DGroup Build(UrdfStageSettings stage,string root,Func<string,UrdfScene> load = null)
    {
        var group=new Model3DGroup();
        var models=new Dictionary<string,Model3DGroup>(StringComparer.OrdinalIgnoreCase);
        foreach(var prop in stage.Props??new())
        {
            string path=prop.Resolve(root);
            if(!models.TryGetValue(path,out var model))models[path]=model=(load?.Invoke(path) ?? UrdfScene.Load(path,optimizeExterior:false)).RootModel;
            // Each instance needs distinct geometry objects for live VR node IDs.
            var item=new Model3DGroup();var copy=model.CloneCurrentValue();
            if(UrdfWhiteboardMarkers.Marker(path) is {} marker)UrdfWhiteboardMarkers.Paint(copy,UrdfWhiteboardMarkers.ColorFor(prop,marker));
            item.Children.Add(copy);
            item.Transform=FloorPlacement(prop, model.Bounds, root);group.Children.Add(item);
        }
        return group;
    }
    internal static Transform3D FloorPlacement(UrdfPropPlacement prop, System.Windows.Media.Media3D.Rect3D bounds, string root = null)
    {
        var placement = Placement(prop);
        bool keep = prop.KeepOnFloor ?? (root != null && UrdfPropDefaults.Read(root, prop.ModelFile).KeepOnFloor);
        if (!keep || bounds.IsEmpty) return placement;
        var transform = new Transform3DGroup(); transform.Children.Add(placement);
        double bottom = prop.FloorContactZ.HasValue ? placement.Transform(new Point3D(0, 0, prop.FloorContactZ.Value)).Z : placement.TransformBounds(bounds).Z;
        transform.Children.Add(new TranslateTransform3D(0, 0, -bottom)); return transform;
    }
    /// <summary>A prop instance's placement in the props group: scale, then roll/pitch/yaw, then position.</summary>
    internal static Transform3D Placement(UrdfPropPlacement prop)
    {
        var transforms=new Transform3DGroup();
        transforms.Children.Add(new ScaleTransform3D(prop.Scale,prop.Scale,prop.Scale));
        transforms.Children.Add(UrdfScene.BuildTransform(new Vector3D(prop.X,prop.Y,prop.Height),
            new Vector3D((prop.Roll%360)*Math.PI/180,(prop.Pitch%360)*Math.PI/180,(prop.Yaw%360)*Math.PI/180)));
        return transforms;
    }
}
