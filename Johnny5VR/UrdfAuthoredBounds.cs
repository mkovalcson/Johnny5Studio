using System.Numerics;
using System.Windows.Media.Media3D;
using System.Xml.Linq;
namespace Johnny5VR;
internal sealed partial class UrdfReader
{
    // The editor anchors the model using hierarchical, axis-aligned visual bounds.
    // Flattened triangle bounds are tighter and produce a different room origin.
    private Rect3D AuthoredBounds(XElement root,string model,AnimationRig rig)
    {
        var links=root.Elements("link").ToDictionary(l=>(string)l.Attribute("name")!);
        var joints=root.Elements("joint").ToArray();
        var children=joints.GroupBy(j=>(string)j.Element("parent")!.Attribute("link")!).ToDictionary(g=>g.Key,g=>g.ToArray());
        var childNames=joints.Select(j=>(string)j.Element("child")!.Attribute("link")!).ToHashSet();
        var meshBounds=new Dictionary<string,Rect3D>(StringComparer.OrdinalIgnoreCase);
        Rect3D Bound(string link)
        {
            var result=Rect3D.Empty;
            foreach(var visual in links[link].Elements("visual"))
            {
                var geometry=visual.Element("geometry");if(geometry==null)continue;
                Rect3D local;
                if(geometry.Element("mesh") is {} mesh)
                {
                    string file=Path.GetFullPath(Path.Combine(Path.GetDirectoryName(model)!,(string)mesh.Attribute("filename")!));
                    string visualName=(string?)visual.Attribute("name")??link;
                    if(rig.Treads?.Layers.TryGetValue(visualName,out var animated)==true)file=animated.Frames[0];
                    if(!meshes.ContainsKey(file))meshes[file]=MeshFile.Read(file);
                    if(!meshBounds.TryGetValue(file,out local))
                    {
                        local=Rect3D.Empty;
                        foreach(var t in meshes[file]){local.Union(new Point3D(t.A.X,t.A.Y,t.A.Z));local.Union(new Point3D(t.B.X,t.B.Y,t.B.Z));local.Union(new Point3D(t.C.X,t.C.Y,t.C.Z));}
                        meshBounds[file]=local;
                    }
                    var scale=Vec((string?)mesh.Attribute("scale"),Vector3.One);
                    local=new MatrixTransform3D(VrPropMath.Wpf(Matrix4x4.CreateScale(scale))).TransformBounds(local);
                }
                else
                {
                    Vector3 size=geometry.Element("box") is {} box?Vec((string?)box.Attribute("size"),Vector3.One):geometry.Element("cylinder") is {} cylinder?new(2*Number(cylinder,"radius"),2*Number(cylinder,"radius"),Number(cylinder,"length")):geometry.Element("sphere") is {} sphere?new Vector3(2*Number(sphere,"radius")):Vector3.Zero;
                    local=new(-size.X/2,-size.Y/2,-size.Z/2,size.X,size.Y,size.Z);
                }
                result.Union(new MatrixTransform3D(VrPropMath.Wpf(Origin(visual.Element("origin")))).TransformBounds(local));
            }
            foreach(var joint in children.GetValueOrDefault(link)??[])
            {
                var bounds=Bound((string)joint.Element("child")!.Attribute("link")!);
                if(!bounds.IsEmpty)result.Union(new MatrixTransform3D(VrPropMath.Wpf(Origin(joint.Element("origin")))).TransformBounds(bounds));
            }
            return result;
        }
        return Bound(links.Keys.First(l=>!childNames.Contains(l)));
    }
}
