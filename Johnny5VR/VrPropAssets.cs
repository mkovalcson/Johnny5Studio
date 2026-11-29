using System.Numerics;
using System.Windows.Media.Media3D;
using ServoAnimator;

namespace Johnny5VR;

internal sealed record VrPropAsset(string File,Vertex[] Solid,Vertex[] Glass,Rect3D Bounds,
    IReadOnlyDictionary<string,(Matrix4x4 Transform,Vector3 Size)> Boxes,UrdfMarkerSpec? Marker);

internal sealed partial class UrdfReader
{
    internal VrPropAsset LoadProp(string file)
    {
        var boxes=new Dictionary<string,(Matrix4x4 Transform,Vector3 Size)>();
        var parts=Read(file,null,boxes:boxes);var solid=new List<Vertex>();var transparent=new List<Vertex>();
        var min=new Vector3(float.PositiveInfinity);var max=new Vector3(float.NegativeInfinity);
        foreach(var part in parts)
        {
            var output=part.Color.W<.99f?transparent:solid;
            foreach(var vertex in new[]{new Vertex(part.T.A,part.T.NA,part.Color),new Vertex(part.T.B,part.T.NB,part.Color),new Vertex(part.T.C,part.T.NC,part.Color)})
            {output.Add(vertex);min=Vector3.Min(min,vertex.Position);max=Vector3.Max(max,vertex.Position);}
        }
        return new(file,solid.ToArray(),transparent.ToArray(),new(min.X,min.Y,min.Z,max.X-min.X,max.Y-min.Y,max.Z-min.Z),boxes,UrdfWhiteboardMarkers.Marker(file));
    }
}

internal static class VrPropMath
{
    internal static Matrix3D Wpf(Matrix4x4 m)=>new(m.M11,m.M12,m.M13,m.M14,m.M21,m.M22,m.M23,m.M24,m.M31,m.M32,m.M33,m.M34,m.M41,m.M42,m.M43,m.M44);
    internal static Matrix4x4 Native(Matrix3D m)=>new((float)m.M11,(float)m.M12,(float)m.M13,(float)m.M14,(float)m.M21,(float)m.M22,(float)m.M23,(float)m.M24,(float)m.M31,(float)m.M32,(float)m.M33,(float)m.M34,(float)m.OffsetX,(float)m.OffsetY,(float)m.OffsetZ,(float)m.M44);
    internal static Matrix3D Floor(UrdfPropPlacement prop,Matrix3D transform,Rect3D bounds)
    {
        double bottom=prop.FloorContactZ.HasValue?transform.Transform(new Point3D(0,0,prop.FloorContactZ.Value)).Z:new MatrixTransform3D(transform).TransformBounds(bounds).Z;
        transform.OffsetZ-=bottom;return transform;
    }
    internal static IEnumerable<UrdfWritingSurface> Surfaces(string id,VrPropAsset asset,Matrix3D placement)
    {
        // The existing native screen helper uses Y-up. Swap Y/Z around that helper,
        // retaining the prop timeline's metre-based, Z-up room coordinates.
        Vector3 Swap(Vector3 v)=>new(v.X,v.Z,v.Y);
        foreach(var link in UrdfWhiteboardMarkers.SurfaceLinks(asset.File))
        {
            if(!asset.Boxes.TryGetValue(link,out var box))throw new InvalidDataException("Writing surface needs a box visual: "+link);
            var world=box.Transform*Native(placement);
            var corners=Enumerable.Range(0,8).Select(i=>Swap(Vector3.Transform(new Vector3((i&1)==0?-box.Size.X/2:box.Size.X/2,(i&2)==0?-box.Size.Y/2:box.Size.Y/2,(i&4)==0?-box.Size.Z/2:box.Size.Z/2),world))).ToArray();
            var screen=TvScreenGeometry.FromBoxCorners(corners,Swap(Vector3.Transform(new(100,0,0),Native(placement))));
            if(screen==null)continue;
            var c=Swap(screen.Center);var n=Swap(screen.Normal);var r=Swap(screen.Right);var u=Swap(screen.Up);
            yield return new(id+"/"+link,new(c.X,c.Y,c.Z),new(n.X,n.Y,n.Z),new(r.X,r.Y,r.Z),new(u.X,u.Y,u.Z),screen.Width,screen.Height);
        }
    }
}

internal sealed partial class AnimationRig
{
    private Vector3? authoredAnchor;
    private Vector3 authoredRotateCenter;
    internal void SetAuthoredRoom(Vector3 anchor,Vector3 rotateCenter){authoredAnchor=anchor;authoredRotateCenter=rotateCenter;}
    private Matrix4x4 AuthoredSceneMotion(Dictionary<string,(double Value,double Stamp,string Servo)> pose,TravelState travel,Matrix4x4 fallback)
    {
        if(authoredAnchor is not {} anchor)return fallback;
        double Value(string servo)=>pose.GetValueOrDefault("servo:"+servo).Value;
        Matrix4x4 Around(Matrix4x4 rotation,Vector3 center)=>Matrix4x4.CreateTranslation(-center)*rotation*Matrix4x4.CreateTranslation(center);
        var spin=Around(Matrix4x4.CreateRotationZ((float)(Value("URDFSpin")*Math.PI/180)),new(.123658047f,.000000084f,.131272970f));
        var rotate=Around(Matrix4x4.CreateRotationX((float)(-Value("URDFRotate")*Math.PI/180)),authoredRotateCenter);
        var heading=Around(Matrix4x4.CreateRotationZ((float)(Value("URDFStageHeading")*Math.PI/180)),anchor);
        // The placement already lifts the native tread floor to zero. Match the
        // editor's XY anchor and rotation centres without lifting the robot twice.
        return spin*rotate*heading*Matrix4x4.CreateTranslation((float)(Value("URDFStageX")/100+travel.X)-anchor.X,(float)(Value("URDFStageY")/100+travel.Y)-anchor.Y,0);
    }
    internal AnimationRig PropSampler()
    {
        var sampler=new AnimationRig(modelFile,configRoot);sampler.SetPlacement(placement);
        if(authoredAnchor is {} anchor)sampler.SetAuthoredRoom(anchor,authoredRotateCenter);return sampler;
    }
    internal Matrix3D PropHand(UrdfPropAnchor hand,Matrix4x4 roomToWorld)
    {
        string link=hand==UrdfPropAnchor.LeftHand?"body_seg_hand_left_link":"body_seg_hand_right_link";
        if(!lastWorlds.TryGetValue(link,out var world))throw new InvalidDataException("This robot has no "+hand+" prop attachment.");
        if(!Matrix4x4.Invert(roomToWorld,out var inverse))throw new InvalidDataException("Invalid prop room transform.");
        return VrPropMath.Wpf(world*lastScene*placement*inverse);
    }
}
