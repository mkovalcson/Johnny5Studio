using System.Numerics;
using System.Runtime.InteropServices;
using SharpDX.Direct3D;
using SharpDX.Direct3D11;
using SharpDX.D3DCompiler;
using SharpDX.DXGI;
using Buffer=SharpDX.Direct3D11.Buffer;
namespace Johnny5VR;
internal sealed partial class Renderer
{
    [StructLayout(LayoutKind.Sequential)]private struct MediaVertex(Vector3 position,Vector2 uv){public Vector3 Position=position;public Vector2 UV=uv;}
    [StructLayout(LayoutKind.Sequential)]private struct MediaConstants{public Matrix4x4 ViewProjection;public Vector4 Parameters;}
    private sealed class MediaSurface:IDisposable
    {
        internal Texture2D? Texture;internal ShaderResourceView? View;internal Buffer? Buffer;internal int Width,Height,Count;internal long Version;internal float Opacity=1;
        public void Dispose(){Texture?.Dispose();View?.Dispose();Buffer?.Dispose();}
    }
    private readonly Dictionary<string,MediaSurface> mediaSurfaces=[];
    private VertexShader? mediaVS;private PixelShader? mediaPS;private InputLayout? mediaLayout;private Buffer? mediaConstants;private SamplerState? mediaSampler;
    internal BeamPlayback BeamState=new(1,0,false,null,0,0);
    internal void SetMediaPicture(string name,TvPicture picture)
    {
        if(!mediaSurfaces.TryGetValue(name,out var surface))mediaSurfaces[name]=surface=new();
        if(surface.Version==picture.Version)return;
        if(surface.Width!=picture.Width||surface.Height!=picture.Height||surface.Texture==null)
        {
            surface.View?.Dispose();surface.Texture?.Dispose();
            surface.Texture=new(device,new Texture2DDescription{Width=picture.Width,Height=picture.Height,MipLevels=1,ArraySize=1,Format=Format.B8G8R8A8_UNorm,SampleDescription=new(1,0),Usage=ResourceUsage.Default,BindFlags=BindFlags.ShaderResource});
            surface.View=new(device,surface.Texture);surface.Width=picture.Width;surface.Height=picture.Height;
        }
        var handle=GCHandle.Alloc(picture.Pixels,GCHandleType.Pinned);try{context.UpdateSubresource(new SharpDX.DataBox(handle.AddrOfPinnedObject(),picture.Width*4,0),surface.Texture);}finally{handle.Free();}
        surface.Version=picture.Version;
    }
    internal void SetMediaGeometry(string name,Vertex[] vertices,Matrix4x4[]? palette=null,float opacity=1)
    {
        if(!mediaSurfaces.TryGetValue(name,out var surface))mediaSurfaces[name]=surface=new();surface.Opacity=opacity;
        var data=vertices.Select(v=>new MediaVertex(palette==null?v.Position:Vector3.Transform(v.Position+v.Normal*.0002f,palette[v.Bone]),v.UV)).ToArray();
        if(data.Length==0){surface.Count=0;return;}
        if(surface.Buffer==null||surface.Count!=data.Length)
        {surface.Buffer?.Dispose();surface.Buffer=new(device,new BufferDescription(data.Length*20,ResourceUsage.Dynamic,BindFlags.VertexBuffer,CpuAccessFlags.Write,ResourceOptionFlags.None,0));}
        var box=context.MapSubresource(surface.Buffer,0,MapMode.WriteDiscard,SharpDX.Direct3D11.MapFlags.None);
        try{SharpDX.Utilities.Write(box.DataPointer,data,0,data.Length);}finally{context.UnmapSubresource(surface.Buffer,0);}surface.Count=data.Length;
    }
    internal void HideMedia(string name){if(mediaSurfaces.TryGetValue(name,out var surface))surface.Count=0;}
    private void DrawMedia(Matrix4x4 viewProjection,string name)
    {
        if(!mediaSurfaces.TryGetValue(name,out var selected)||selected.Count==0||selected.View==null)return;
        if(mediaVS==null)
        {
            const string shader="""
            cbuffer Media:register(b0){row_major float4x4 vp;float4 parameters;};Texture2D image:register(t0);SamplerState linearSampler:register(s0);
            struct Input{float3 position:POSITION;float2 uv:TEXCOORD0;};struct Pixel{float4 position:SV_POSITION;float2 uv:TEXCOORD0;};
            Pixel VS(Input p){Pixel o;o.position=mul(float4(p.position,1),vp);o.uv=p.uv;return o;}
            float4 PS(Pixel p):SV_TARGET{float4 c=image.Sample(linearSampler,p.uv);clip(c.a*parameters.x-.002);return float4(c.rgb,c.a*parameters.x);}
            """;
            using var vs=ShaderBytecode.Compile(shader,"VS","vs_5_0");using var ps=ShaderBytecode.Compile(shader,"PS","ps_5_0");
            mediaVS=new(device,vs);mediaPS=new(device,ps);mediaLayout=new(device,vs,[new("POSITION",0,Format.R32G32B32_Float,0,0),new("TEXCOORD",0,Format.R32G32_Float,12,0)]);
            mediaConstants=new(device,80,ResourceUsage.Default,BindFlags.ConstantBuffer,CpuAccessFlags.None,ResourceOptionFlags.None,0);
            mediaSampler=new(device,new SamplerStateDescription{Filter=Filter.MinMagMipLinear,AddressU=TextureAddressMode.Wrap,AddressV=TextureAddressMode.Wrap,AddressW=TextureAddressMode.Clamp,MaximumLod=float.MaxValue});
        }
        context.InputAssembler.InputLayout=mediaLayout;context.InputAssembler.PrimitiveTopology=PrimitiveTopology.TriangleList;context.VertexShader.Set(mediaVS);context.PixelShader.Set(mediaPS);
        context.VertexShader.SetConstantBuffer(0,mediaConstants);context.PixelShader.SetConstantBuffer(0,mediaConstants);context.PixelShader.SetSampler(0,mediaSampler);
        context.OutputMerger.SetDepthStencilState(name=="environment"?solidDepth:glassDepth);context.OutputMerger.SetBlendState(blend);
        foreach(var surface in new[]{selected})
        {
            if(surface.Count==0||surface.View==null||surface.Opacity<=0)continue;
            var data=new MediaConstants{ViewProjection=viewProjection,Parameters=new(surface.Opacity,0,0,0)};context.UpdateSubresource(ref data,mediaConstants);
            context.PixelShader.SetShaderResource(0,surface.View);context.InputAssembler.SetVertexBuffers(0,new VertexBufferBinding(surface.Buffer,20,0));context.Draw(surface.Count,0);
        }
        context.PixelShader.SetShaderResource(0,null);context.InputAssembler.InputLayout=layout;context.VertexShader.Set(vertexShader);context.PixelShader.Set(pixelShader);
        context.VertexShader.SetConstantBuffer(0,constants);context.PixelShader.SetConstantBuffer(0,constants);context.PixelShader.SetSampler(0,textureSampler);context.OutputMerger.SetDepthStencilState(solidDepth);context.OutputMerger.SetBlendState(null);
    }
    private void DisposeMedia(){foreach(var surface in mediaSurfaces.Values)surface.Dispose();mediaSurfaces.Clear();mediaVS?.Dispose();mediaPS?.Dispose();mediaLayout?.Dispose();mediaConstants?.Dispose();mediaSampler?.Dispose();}
}

