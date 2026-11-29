using System.Globalization;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Xml.Linq;

namespace Johnny5VR;

[StructLayout(LayoutKind.Sequential)]
internal struct Vertex(Vector3 position, Vector3 normal, Vector4 color)
{
    public Vector3 Position=position;
    public Vector3 Normal=normal;
    public Vector4 Color=color;
    public int Bone;
    public Vector3 IrisMorph;
    public int Iris;
    public Vector2 UV;
    public int Mouth;
    internal const int Stride=72;
}
internal sealed record TreadFrameSet(int Side,Vertex[][] Frames);
/// <summary>A box visual in VR space: its 8 corners, a point on the side its screen faces, and its optional
/// &lt;tv_screen superellipse_exponent="n" background="#RRGGBB"/&gt; look (square corners and black margins by default).</summary>
internal sealed record TvBox(Vector3[] Corners,Vector3 Viewer,TvScreenLook Look);
internal readonly record struct TvScreenLook(float Exponent,Vector3 Ground);
internal readonly record struct Triangle(Vector3 A,Vector3 B,Vector3 C,Vector3 NA,Vector3 NB,Vector3 NC);
internal sealed record SceneData(Vertex[] Opaque,Vertex[] Glass,int Visuals,Vector3 Min,Vector3 Max,string[] Warnings,float RobotHeightMetres)
{
    internal AnimationRig? Rig {get;init;}
    internal Vector3 RobotAnchor {get;init;}
    internal Matrix4x4 PropsPlacement {get;init;}=Matrix4x4.Identity;
    internal Vector3 RobotWorldAnchor {get;init;}
    internal Vertex[] LcdVertices {get;init;}=[];
    internal TreadFrameSet[] Treads {get;init;}=[];
    /// <summary>Box visuals that can be TV screens, by link name: the backdrop's first, then each placed prop's
    /// (the first prop with a link wins). TV Front names its screen by link.</summary>
    internal IReadOnlyDictionary<string,TvBox> TvBoxes {get;init;}=new Dictionary<string,TvBox>();
    /// <summary>The backdrop's own origin in VR space: the room side that a backdrop TV screen faces.</summary>
    internal Vector3 StageOrigin {get;init;}
    internal TvScreenGeometry? TvScreen(string link)=>TvBoxes.TryGetValue(link,out var box)&&TvScreenGeometry.FromBoxCorners(box.Corners,box.Viewer) is {} screen
        ?screen with{Exponent=box.Look.Exponent,Ground=box.Look.Ground}:null;
    internal int Triangles => (Opaque.Length+Glass.Length+Treads.Sum(t=>t.Frames[0].Length))/3;
}

// Independent, read-only URDF importer. No editor assemblies or settings are loaded.
internal sealed partial class UrdfReader
{
    private readonly Dictionary<string,Triangle[]> meshes=new(StringComparer.OrdinalIgnoreCase);
    private readonly List<string> warnings=[];
    private readonly List<Vertex> opaque=[];
    private readonly List<Vertex> glass=[];
    private int visuals;
    private System.Windows.Media.Media3D.Rect3D authoredBounds;
    private readonly List<(TreadLayerDefinition Definition,Part[][] Frames)> treadParts=[];
    internal Vector3 Min {get;private set;}=new(float.PositiveInfinity);
    internal Vector3 Max {get;private set;}=new(float.NegativeInfinity);
    internal SceneData Load(ViewerSettings settings,IProgress<string>? progress=null)
    {
        var rig=new AnimationRig(settings.Resolve(settings.Robot),settings.ConfigFolder,settings.BufferedProfile?.Servos,settings.BufferedProfile?.Configuration);
        string robotPath = settings.Resolve(settings.Robot);
        var normalCache = rig.SmoothCurvedBodySurfaces
            ? new ServoAnimator.SurfaceNormalCache(robotPath, "vr-player") : null;
        var robot = Read(robotPath, progress, rig, normalCache);
        var rawMin=new Vector3(float.PositiveInfinity);var rawMax=new Vector3(float.NegativeInfinity);
        foreach(var part in robot)
        {rawMin=Vector3.Min(rawMin,Vector3.Min(part.T.A,Vector3.Min(part.T.B,part.T.C)));rawMax=Vector3.Max(rawMax,Vector3.Max(part.T.A,Vector3.Max(part.T.B,part.T.C)));}
        var bottom=rawMin.Z;var top=rawMax.Z;
        var robotAnchor=new Vector3((rawMin.X+rawMax.X)/2,(rawMin.Y+rawMax.Y)/2,bottom);
        if(settings.AuthoredPropPlacement)
        {
            var bounds=authoredBounds;robotAnchor=new((float)(bounds.X+bounds.SizeX/2),(float)(bounds.Y+bounds.SizeY/2),bottom);
            rig.SetAuthoredRoom(robotAnchor,new((float)(bounds.X+bounds.SizeX),(float)(bounds.Y+bounds.SizeY/2),(float)(bounds.Z+bounds.SizeZ/2)));
        }
        float nativeHeight=top-bottom;
        const float robotScale=1;
        // URDF: X forward, Y left, Z up. VR: X right, Y up, forward -Z.
        // Turn the set toward the viewer, preserving relative robot/backdrop positions.
        var axes=new Matrix4x4(0,0,1,0, 1,0,0,0, 0,1,0,0, 0,0,0,1);
        var placement=axes
            *Matrix4x4.CreateRotationY(settings.Heading*MathF.PI/180)
            *Matrix4x4.CreateTranslation(settings.Horizontal,0,-settings.Distance);
        var robotPlacement=Matrix4x4.CreateScale(robotScale)*Matrix4x4.CreateTranslation(0,0,-bottom*robotScale)*placement;
        rig.SetPlacement(robotPlacement);
        var lcdVertices=new List<Vertex>();
        foreach(var p in robot)if(rig.Treads?.Layers.ContainsKey(p.Name)!=true)
        {
            if(p.UV==null)Add(p.T,p.Color,robotPlacement,p.Bone,p.Morph,p.Iris,p.Mouth,vertexBones:p.VertexBones);
            else{Add(p.T,p.Color,robotPlacement,p.Bone,output:lcdVertices);for(int i=0;i<3;i++){var v=lcdVertices[lcdVertices.Count-3+i];v.UV=p.UV[i];lcdVertices[lcdVertices.Count-3+i]=v;}}
        }
        var animatedTreads=treadParts.Select(layer=>new TreadFrameSet(layer.Definition.Side,layer.Frames.Select(frame=>
        {
            var vertices=new List<Vertex>();foreach(var p in frame)Add(p.T,p.Color,robotPlacement,p.Bone,p.Morph,p.Iris,p.Mouth,vertices);return vertices.ToArray();
        }).ToArray())).ToArray();
        var tvBoxes=new Dictionary<string,TvBox>(StringComparer.Ordinal);var stageOrigin=Vector3.Zero;
        static Vector3[] Corners((Matrix4x4 Transform,Vector3 Size) box,Matrix4x4 world)=>Enumerable.Range(0,8).Select(i=>Vector3.Transform(new Vector3((i&1)==0?-box.Size.X/2:box.Size.X/2,(i&2)==0?-box.Size.Y/2:box.Size.Y/2,(i&4)==0?-box.Size.Z/2:box.Size.Z/2),box.Transform*world)).ToArray();
        if(!string.IsNullOrWhiteSpace(settings.Backdrop))
        {
            var boxes=new Dictionary<string,(Matrix4x4 Transform,Vector3 Size)>(StringComparer.Ordinal);var screenExponents=new Dictionary<string,TvScreenLook>(StringComparer.Ordinal);
            var stage=Read(settings.Resolve(settings.Backdrop),progress,boxes:boxes,screenExponents:screenExponents);
            var stageSetup=settings.PlaybackStage;
            var floor=stage.Where(p=>p.Name=="backdrop_floor_visual").ToArray();
            if(stageSetup?.DetectFloor==true && stage.FirstOrDefault(p=>p.FloorLink!="") is {} tagged)
                floor=stage.Where(p=>p.FloorLink==tagged.FloorLink).ToArray();
            float stageFloor=stageSetup?.DetectFloor==false?(float)stageSetup.FloorHeight:
                floor.Length>0?floor.Max(p=>Math.Max(p.T.A.Z,Math.Max(p.T.B.Z,p.T.C.Z))):(float)(stageSetup?.FloorHeight??bottom);
            var stageTransform=Matrix4x4.CreateTranslation(0,0,-stageFloor)*placement;
            foreach(var p in stage)Add(p.T,p.Color,stageTransform);
            stageOrigin=Vector3.Transform(Vector3.Zero,stageTransform);
            foreach(var (link,box) in boxes)tvBoxes[link]=new(Corners(box,stageTransform),stageOrigin,screenExponents.GetValueOrDefault(link));
        }
        var setup=settings.PlaybackStage;
            if(setup!=null)
            {
                if(!string.IsNullOrWhiteSpace(settings.Backdrop))setup.Validate(settings.ConfigFolder);
                var propModels=new Dictionary<string,(List<Part> Parts,Dictionary<string,(Matrix4x4 Transform,Vector3 Size)> Boxes,Dictionary<string,TvScreenLook> Exponents)>(StringComparer.OrdinalIgnoreCase);
                foreach(var prop in setup.Props??new())
                {
                    string path=prop.Resolve(settings.ConfigFolder);
                    if(!propModels.TryGetValue(path,out var model))
                    {
                        var propBoxes=new Dictionary<string,(Matrix4x4 Transform,Vector3 Size)>(StringComparer.Ordinal);var propExponents=new Dictionary<string,TvScreenLook>(StringComparer.Ordinal);
                        propModels[path]=model=(Read(path,progress,boxes:propBoxes,screenExponents:propExponents),propBoxes,propExponents);
                    }
                    var parts=model.Parts;
                    const float radians=MathF.PI/180;
                    var transform=Matrix4x4.CreateScale((float)prop.Scale)*Matrix4x4.CreateRotationX((float)(prop.Roll%360)*radians)
                        *Matrix4x4.CreateRotationY((float)(prop.Pitch%360)*radians)*Matrix4x4.CreateRotationZ((float)(prop.Yaw%360)*radians)
                        *Matrix4x4.CreateTranslation((float)prop.X,(float)prop.Y,(float)prop.Height);
                    if(prop.KeepOnFloor??ServoAnimator.UrdfPropDefaults.Read(settings.ConfigFolder,prop.ModelFile).KeepOnFloor)
                    {
                        float propBottom=prop.FloorContactZ.HasValue?Vector3.Transform(new(0,0,(float)prop.FloorContactZ.Value),transform).Z:
                            parts.SelectMany(p=>new[]{p.T.A,p.T.B,p.T.C}).Min(v=>Vector3.Transform(v,transform).Z);
                        transform*=Matrix4x4.CreateTranslation(0,0,-propBottom);
                    }
                    transform*=placement;
                    foreach(var part in parts)Add(part.T,part.Color,transform);
                    // A prop's screen faces the prop's front (+X), like the editor's.
                    var front=Vector3.Transform(new Vector3(100,0,0),transform);
                    foreach(var (link,box) in model.Boxes)tvBoxes.TryAdd(link,new(Corners(box,transform),front,model.Exponents.GetValueOrDefault(link)));
                }
            }
        if(string.IsNullOrWhiteSpace(settings.Backdrop))
            foreach(var t in Shapes.Box(new(30,.02f,30)))Add(t,new(.14f,.17f,.21f,1),Matrix4x4.CreateTranslation(0,-.012f,0));
        if(settings.FloorGrid)AddGrid();
        return new(opaque.ToArray(),glass.ToArray(),visuals,Min,Max,warnings.Distinct().ToArray(),nativeHeight){Rig=rig,RobotAnchor=robotAnchor,RobotWorldAnchor=Vector3.Transform(robotAnchor,robotPlacement),PropsPlacement=placement,Treads=animatedTreads,LcdVertices=lcdVertices.ToArray(),TvBoxes=tvBoxes,StageOrigin=stageOrigin};
    }
    private record Part(Triangle T,Vector4 Color,string Name,int Bone,Vector3[]? Morph,int Iris,int Mouth=0,string FloorLink="", (int A,int B,int C)? VertexBones=null,Vector2[]? UV=null);
    private List<Part> Read(string path,IProgress<string>? progress,AnimationRig? rig=null,
        ServoAnimator.SurfaceNormalCache? normalCache=null,Dictionary<string,(Matrix4x4 Transform,Vector3 Size)>? boxes=null,Dictionary<string,TvScreenLook>? screenExponents=null)
    {
        progress?.Report("Reading "+Path.GetFileName(Path.GetDirectoryName(path))+"…");
        var root=XDocument.Load(path).Root??throw new InvalidDataException("URDF has no root.");
        var materials=root.Elements("material").Where(m=>m.Attribute("name")!=null)
            .ToDictionary(m=>(string)m.Attribute("name")!,m=>Color(m),StringComparer.Ordinal);
        var links=root.Elements("link").ToDictionary(l=>(string)l.Attribute("name")!);
        var joints=root.Elements("joint").ToArray();
        var children=joints.ToDictionary(j=>(string)j.Element("child")!.Attribute("link")!);
        var worlds=new Dictionary<string,Matrix4x4>();
        var visiting=new HashSet<string>();
        Matrix4x4 World(string name)
        {
            if(worlds.TryGetValue(name,out var existing))return existing;
            if(!links.ContainsKey(name)||!visiting.Add(name))throw new InvalidDataException("Invalid/cyclic URDF link: "+name);
            var world=children.TryGetValue(name,out var j)?Origin(j.Element("origin"))*World((string)j.Element("parent")!.Attribute("link")!):Matrix4x4.Identity;
            visiting.Remove(name);return worlds[name]=world;
        }
        var parts=new List<Part>();int index=0;
        if(screenExponents!=null)
            foreach(var link in links)
                if(link.Value.Element("tv_screen") is {} screen)
                {
                    float exponent=float.TryParse((string?)screen.Attribute("superellipse_exponent"),NumberStyles.Float,CultureInfo.InvariantCulture,out float n)&&float.IsFinite(n)&&n>=1&&n<=100?n:0;
                    string hex=((string?)screen.Attribute("background")??"").Trim().TrimStart('#');
                    var ground=hex.Length==6&&int.TryParse(hex,NumberStyles.HexNumber,CultureInfo.InvariantCulture,out int rgb)?new Vector3((rgb>>16&255)/255f,(rgb>>8&255)/255f,(rgb&255)/255f):Vector3.Zero;
                    screenExponents[link.Key]=new(exponent,ground);
                }
        foreach(var link in links)
        foreach(var visual in link.Value.Elements("visual"))
        {
            string name=(string?)visual.Attribute("name")??link.Key;
            if(++index%30==0)progress?.Report($"Loading {Path.GetFileName(Path.GetDirectoryName(path))} · {index} parts…");
            // Keep accessory geometry available; the rig selects None/Laser/Toolbox per frame.
            var material=visual.Element("material");
            string mat=(string?)material?.Attribute("name")??"";
            var color=material?.Element("color")!=null?Color(material):materials.GetValueOrDefault(mat,new Vector4(.65f,.68f,.72f,1));
            var transform=Origin(visual.Element("origin"))*World(link.Key);
            Matrix4x4.Invert(transform,out var inverse);var normalMatrix=Matrix4x4.Transpose(inverse);
            var geometry=visual.Element("geometry");if(geometry==null)continue;
            string floorLink=link.Key.Contains("floor",StringComparison.OrdinalIgnoreCase)&&ReferenceEquals(link.Value.Element("visual"),visual)&&geometry.Element("box")!=null?link.Key:"";
            Triangle[] triangles;
            if(geometry.Element("mesh") is {} mesh)
            {
                string filename=(string?)mesh.Attribute("filename")??throw new InvalidDataException("Mesh filename is missing.");
                if(filename.StartsWith("package://"))throw new NotSupportedException("Package URIs need local paths: "+filename);
                string file=Path.GetFullPath(Path.Combine(Path.GetDirectoryName(path)!,filename.Replace('/',Path.DirectorySeparatorChar)));
                if(!meshes.TryGetValue(file,out triangles!))
                {
                    triangles=MeshFile.Read(file);
                    if (normalCache != null && ServoAnimator.UrdfBodySurfaceSmoothing.Includes(filename))
                        triangles = CurvedSurfaces.LoadSmoothed(triangles, normalCache.Open(file, "", triangles.Length * 3));
                    meshes[file]=triangles;
                }
                var scale=Vec((string?)mesh.Attribute("scale"),Vector3.One);
                transform=Matrix4x4.CreateScale(scale)*transform;
                Matrix4x4.Invert(transform,out inverse);normalMatrix=Matrix4x4.Transpose(inverse);
            }
            else if(geometry.Element("box") is {} box)
            {
                var size=Vec((string?)box.Attribute("size"),Vector3.One);triangles=Shapes.Box(size);
                if(boxes!=null&&!boxes.ContainsKey(link.Key))boxes[link.Key]=(transform,size);   // the link's first box visual
            }
            else if(geometry.Element("cylinder") is {} cylinder)triangles=Shapes.Cylinder(Number(cylinder,"radius"),Number(cylinder,"length"));
            else if(geometry.Element("sphere") is {} sphere)triangles=Shapes.Sphere(Number(sphere,"radius"));
            else throw new NotSupportedException("Unsupported geometry in "+name);
            bool lcd=name=="johnny5_lcd_screen";
            var lcdPoints=lcd?triangles.SelectMany(t=>new[]{t.A,t.B,t.C}).ToArray():[];
            double aMin=lcd?lcdPoints.Min(p=>Math.Atan2(p.Y,p.X)):0,aMax=lcd?lcdPoints.Max(p=>Math.Atan2(p.Y,p.X)):1;
            float zMin=lcd?lcdPoints.Min(p=>p.Z):0,zMax=lcd?lcdPoints.Max(p=>p.Z):1;
            Vector2 Uv(Vector3 p)=>new((float)((Math.Atan2(p.Y,p.X)-aMin)/Math.Max(1e-9,aMax-aMin)),(zMax-p.Z)/Math.Max(1e-9f,zMax-zMin));
            bool iris=name.EndsWith("_iris_disc");
            Vector3 Morph(Vector3 p)
            {
                var radial=new Vector3(p.X,p.Y,0);float r=radial.Length();
                return r<1e-8f?Vector3.Zero:Vector3.TransformNormal(radial/r*Math.Clamp((.02286f-r)/.01143f,0,1),transform);
            }
            bool flexible = rig?.Bellows is { } boot && boot.Visual == name && boot.Shell == link.Key;
            int mouth=MouthId(mat);
            if(mouth is 192 or 193)color.W=.5f;
            Part PartFor(Triangle t)=>new(new(
                Vector3.Transform(t.A,transform),Vector3.Transform(t.B,transform),Vector3.Transform(t.C,transform),
                SafeNormal(Vector3.TransformNormal(t.NA,normalMatrix)),SafeNormal(Vector3.TransformNormal(t.NB,normalMatrix)),SafeNormal(Vector3.TransformNormal(t.NC,normalMatrix))),color,name,rig?.Bone(link.Key)??0,iris?[Morph(t.A),Morph(t.B),Morph(t.C)]:null,iris?(name.StartsWith("left")?1:2):0,mouth,floorLink,
                    flexible ? (rig!.BellowsBone(t.A), rig.BellowsBone(t.B), rig.BellowsBone(t.C)) : null,lcd?[Uv(t.A),Uv(t.B),Uv(t.C)]:null);
            foreach(var t in triangles)parts.Add(PartFor(t));
            if(rig?.Treads is {} tread&&tread.Layers.TryGetValue(name,out var layer))
            {
                if(layer.Link!=link.Key)throw new InvalidDataException("Tread animation link does not match its URDF visual: "+name);
                treadParts.Add((layer, layer.Frames.Select(file =>
                {
                    var frame = MeshFile.Read(file);
                    if (normalCache != null)
                        frame = CurvedSurfaces.LoadSmoothed(frame, normalCache.Open(file, "", frame.Length * 3));
                    return frame.Select(PartFor).ToArray();
                }).ToArray()));
            }
            if(material?.Element("texture")!=null||root.Elements("material").Any(m=>(string?)m.Attribute("name")==mat&&m.Element("texture")!=null))
                warnings.Add("Texture maps are not supported yet; showing the base color for "+mat+".");
            visuals++;
        }
        if(rig!=null){authoredBounds=AuthoredBounds(root,path,rig);AddRingGeometry(parts,rig,World);}
        if(parts.Count==0)throw new InvalidDataException("No visible triangles in "+path);
        return parts;
    }
    internal static int MouthId(string material)
    {
        if(material=="left_pupil_dynamic")return 192;
        if(material=="right_pupil_dynamic")return 193;
        if(material.Length>=10&&material.StartsWith("lip_led_")&&int.TryParse(material.AsSpan(8,2),out int lip)&&lip<14)return lip+1;
        int at=material.LastIndexOf("_s",StringComparison.Ordinal);
        if(material.StartsWith("mouth_side_")&&at>=0&&material.Length>=at+4&&int.TryParse(material.AsSpan(at+2,2),out int station)&&station<12)return (material.StartsWith("mouth_side_red_")?32:64)+station;
        return 0;
    }
    private void Add(Triangle t,Vector4 color,Matrix4x4 world,int bone=0,Vector3[]? morph=null,int iris=0,int mouth=0,List<Vertex>? output=null, (int A,int B,int C)? vertexBones=null)
    {
        var target=output??(color.W<.99f?glass:opaque);
        Matrix4x4.Invert(world,out var inverse);var n=Matrix4x4.Transpose(inverse);
        int index=0;
        void V(Vector3 p,Vector3 normal,int positionBone)
        {
            p=Vector3.Transform(p,world);Min=Vector3.Min(Min,p);Max=Vector3.Max(Max,p);
            target.Add(new(p,SafeNormal(Vector3.TransformNormal(normal,n)),color){Bone=positionBone,Iris=iris,Mouth=mouth,IrisMorph=morph==null?Vector3.Zero:Vector3.TransformNormal(morph[index],world)});index++;
        }
        V(t.A,t.NA,vertexBones?.A??bone);V(t.B,t.NB,vertexBones?.B??bone);V(t.C,t.NC,vertexBones?.C??bone);
    }
    private void AddGrid()
    {
        for(int i=-12;i<=12;i++)
        {
            var color=new Vector4(.24f,.28f,.32f,1);
            foreach(var t in Shapes.Box(new(.006f,.001f,24)))Add(t,color,Matrix4x4.CreateTranslation(i,.002f,0));
            foreach(var t in Shapes.Box(new(24,.001f,.006f)))Add(t,color,Matrix4x4.CreateTranslation(0,.002f,i));
        }
    }
    internal static Vector3 SafeNormal(Vector3 n)=>n.LengthSquared()>1e-14f?Vector3.Normalize(n):Vector3.UnitZ;
    internal static float Number(XElement e,string a)=>float.Parse((string?)e.Attribute(a)??"0",CultureInfo.InvariantCulture);
    internal static Vector3 Vec(string? text,Vector3 fallback)
    {
        if(string.IsNullOrWhiteSpace(text))return fallback;
        var x=text.Split((char[]?)null,StringSplitOptions.RemoveEmptyEntries).Select(v=>float.Parse(v,CultureInfo.InvariantCulture)).ToArray();
        if(x.Length!=3||x.Any(v=>!float.IsFinite(v)))throw new InvalidDataException("Invalid vector: "+text);
        return new(x[0],x[1],x[2]);
    }
    private static Vector4 Color(XElement e)
    {
        var a=((string?)e.Element("color")?.Attribute("rgba")??"0.65 0.68 0.72 1").Split(' ',StringSplitOptions.RemoveEmptyEntries).Select(v=>float.Parse(v,CultureInfo.InvariantCulture)).ToArray();
        if(a.Length!=4||a.Any(v=>!float.IsFinite(v)))throw new InvalidDataException("Invalid material color.");
        return Vector4.Clamp(new(a[0],a[1],a[2],a[3]),Vector4.Zero,Vector4.One);
    }
    internal static Matrix4x4 Origin(XElement? e)
    {
        var xyz=Vec((string?)e?.Attribute("xyz"),Vector3.Zero);var rpy=Vec((string?)e?.Attribute("rpy"),Vector3.Zero);
        return Matrix4x4.CreateRotationX(rpy.X)*Matrix4x4.CreateRotationY(rpy.Y)*Matrix4x4.CreateRotationZ(rpy.Z)*Matrix4x4.CreateTranslation(xyz);
    }
}



