using System.Numerics;
using System.Windows.Media.Media3D;
using ServoAnimator;
using SharpDX.Direct3D11;
using Buffer=SharpDX.Direct3D11.Buffer;

namespace Johnny5VR;
internal sealed partial class Renderer
{
    private sealed class PropBuffers:IDisposable
    {
        internal Buffer? Solid,Glass;internal int SolidCount,GlassCount;
        public void Dispose(){Solid?.Dispose();Glass?.Dispose();}
    }
    private readonly Dictionary<(string File,string Color),PropBuffers> propBuffers=[];
    private IReadOnlyList<VrPropDraw> timelineProps=[];
    private Buffer? propBones,inkVertices;
    private ShaderResourceView? propBoneView;
    private int inkCount,inkCapacity;
    private string inkSignature="";
    private Matrix4x4 inkWorld=Matrix4x4.Identity;
    internal int PropBufferAllocations {get;private set;}
    internal int InkBufferAllocations {get;private set;}
    internal int TimelinePropCount=>timelineProps.Count;
    internal int TimelineInkVertexCount=>inkCount;

    private PropBuffers PropModel(VrPropAsset asset,UrdfPropPlacement placement)
    {
        var color=UrdfWhiteboardMarkers.ColorFor(placement,asset.Marker);
        var key=(asset.File,asset.Marker==null?"":color.ToString());
        if(propBuffers.TryGetValue(key,out var known))return known;
        Vertex[] Paint(Vertex[] input)
        {
            if(asset.Marker==null)return input;
            var copy=(Vertex[])input.Clone();
            for(int i=0;i<copy.Length;i++)
                if(copy[i].Color.X>.99f&&copy[i].Color.Y<.01f&&copy[i].Color.Z>.99f)
                    copy[i].Color=new(color.R/255f,color.G/255f,color.B/255f,copy[i].Color.W);
            return copy;
        }
        var result=new PropBuffers{SolidCount=asset.Solid.Length,GlassCount=asset.Glass.Length};
        try
        {
            if(result.SolidCount>0)result.Solid=Buffer.Create(device,BindFlags.VertexBuffer,Paint(asset.Solid));
            if(result.GlassCount>0)result.Glass=Buffer.Create(device,BindFlags.VertexBuffer,Paint(asset.Glass));
            propBuffers.Add(key,result);PropBufferAllocations++;return result;
        }
        catch{result.Dispose();throw;}
    }
    internal void PrepareTimelineProps(VrPropPlayback playback)
    {
        foreach(var item in playback.Models)PropModel(item.Asset,item.Placement);
    }
    internal void UpdateTimelineProps(VrPropPlaybackFrame frame)
    {
        timelineProps=frame.Props;inkWorld=frame.RoomToWorld;
        foreach(var item in timelineProps)PropModel(item.Asset,item.Placement);
        string signature=frame.Ink.Count==0?"":string.Join(";",frame.Ink.Select(s=>s.Color+":"+s.Normal+":"+s.Points.Count+":"+s.Points[^1]));
        if(signature==inkSignature)return;
        inkSignature=signature;
        var vertices=new List<Vertex>();
        foreach(var stroke in frame.Ink)
        {
            var normal=stroke.Normal;var lift=normal*.0012;double half=UrdfWhiteboardMarkers.InkWidth/2;
            var color=new Vector4(stroke.Color.R/255f,stroke.Color.G/255f,stroke.Color.B/255f,1);
            void Quad(Point3D a,Point3D b,Point3D c,Point3D d)
            {
                foreach(var p in new[]{a,b,c,a,c,d})vertices.Add(new(new((float)p.X,(float)p.Y,(float)p.Z),new((float)normal.X,(float)normal.Y,(float)normal.Z),color));
            }
            if(stroke.Points.Count==1)
            {
                var any=Math.Abs(normal.Z)<.9?new Vector3D(0,0,1):new Vector3D(1,0,0);var u=Vector3D.CrossProduct(normal,any);u.Normalize();u*=half;
                var v=Vector3D.CrossProduct(normal,u);v.Normalize();v*=half;var p=stroke.Points[0]+lift;
                Quad(p-u-v,p+u-v,p+u+v,p-u+v);
            }
            for(int i=0;i+1<stroke.Points.Count;i++)
            {
                var along=stroke.Points[i+1]-stroke.Points[i];if(along.Length<1e-9)continue;along.Normalize();
                var side=Vector3D.CrossProduct(normal,along);side.Normalize();side*=half;
                var a=stroke.Points[i]-along*half;var b=stroke.Points[i+1]+along*half;
                Quad(a-side+lift,b-side+lift,b+side+lift,a+side+lift);
            }
        }
        inkCount=vertices.Count;if(inkCount==0)return;
        if(inkVertices==null||inkCapacity<inkCount)
        {
            inkCapacity=Math.Max(256,inkCount*2);inkVertices?.Dispose();
            inkVertices=new Buffer(device,new BufferDescription(inkCapacity*Vertex.Stride,ResourceUsage.Dynamic,BindFlags.VertexBuffer,CpuAccessFlags.Write,ResourceOptionFlags.None,0));InkBufferAllocations++;
        }
        var data=vertices.ToArray();var mapped=context.MapSubresource(inkVertices,0,MapMode.WriteDiscard,MapFlags.None);
        try{SharpDX.Utilities.Write(mapped.DataPointer,data,0,data.Length);}finally{context.UnmapSubresource(inkVertices,0);}
    }
    internal void HideTimelineProps(){timelineProps=[];inkCount=0;inkSignature="";}
    private void ClearTimelineProps()
    {
        HideTimelineProps();foreach(var model in propBuffers.Values)model.Dispose();propBuffers.Clear();
        inkVertices?.Dispose();inkVertices=null;inkCapacity=0;propBoneView?.Dispose();propBoneView=null;propBones?.Dispose();propBones=null;
    }
    private void PropTransform(Matrix4x4 transform)
    {
        if(propBones==null)
        {
            propBones=new Buffer(device,new BufferDescription(64,ResourceUsage.Default,BindFlags.ShaderResource,CpuAccessFlags.None,ResourceOptionFlags.BufferStructured,64));propBoneView=new(device,propBones);
        }
        context.UpdateSubresource(new[]{transform},propBones);context.VertexShader.SetShaderResource(0,propBoneView);
    }
    private void DrawTimelineProps(ref Frame frame,bool transparent)
    {
        if(timelineProps.Count==0)return;
        frame.Flags=Vector4.Zero;context.UpdateSubresource(ref frame,constants);
        context.OutputMerger.SetDepthStencilState(transparent?glassDepth:solidDepth);context.OutputMerger.SetBlendState(transparent?blend:null);
        foreach(var prop in timelineProps)
        {
            var model=PropModel(prop.Asset,prop.Placement);var buffer=transparent?model.Glass:model.Solid;if(buffer==null)continue;
            PropTransform(prop.World);context.InputAssembler.SetVertexBuffers(0,new VertexBufferBinding(buffer,Vertex.Stride,0));context.Draw(transparent?model.GlassCount:model.SolidCount,0);
        }
        context.VertexShader.SetShaderResource(0,boneView);
    }
    private void DrawTimelineInk(ref Frame frame)
    {
        if(inkVertices==null||inkCount==0)return;
        frame.Flags=new(0,0,1,0);context.UpdateSubresource(ref frame,constants);
        context.OutputMerger.SetDepthStencilState(solidDepth);context.OutputMerger.SetBlendState(null);PropTransform(inkWorld);
        context.InputAssembler.SetVertexBuffers(0,new VertexBufferBinding(inkVertices,Vertex.Stride,0));context.Draw(inkCount,0);
        context.VertexShader.SetShaderResource(0,boneView);
    }
}
