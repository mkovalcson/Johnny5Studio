using System.Numerics;
using System.Runtime.InteropServices;
using SharpDX.D3DCompiler;
using SharpDX.Direct3D;
using SharpDX.Direct3D11;
using SharpDX.DXGI;
using Buffer=SharpDX.Direct3D11.Buffer;

namespace Johnny5VR;

// TV Show: the picture drawn over the backdrop TV's screen face. Like the editor's overlay it is drawn after
// the scene without depth testing (the screen box sits just behind the curved CRT glass), on a black ground
// that fades in with the picture.
internal sealed partial class Renderer
{
    [StructLayout(LayoutKind.Sequential)]
    private struct TvConstants{public Matrix4x4 WorldViewProjection;public Vector4 Uv;public Vector4 Fade;public Vector4 Ground;}
    private VertexShader? tvVertex;
    private PixelShader? tvPixel;
    private Buffer? tvConstants;
    private DepthStencilState? tvDepth;
    private SamplerState? tvSampler;
    private Texture2D? tvTexture;
    private ShaderResourceView? tvView;
    private int tvWidth,tvHeight;
    private long tvVersion;
    internal TvScreenGeometry? TvScreen;
    internal float TvOpacity;
    internal TvPictureFit TvFit;

    /// <summary>Upload a picture for the TV (skipped when it is the one already shown).</summary>
    internal void SetTvPicture(TvPicture picture)
    {
        if(picture.Version==tvVersion&&tvTexture!=null)return;
        if(tvTexture==null||tvWidth!=picture.Width||tvHeight!=picture.Height)
        {
            tvView?.Dispose();tvTexture?.Dispose();
            tvTexture=new(device,new Texture2DDescription{Width=picture.Width,Height=picture.Height,MipLevels=1,ArraySize=1,Format=Format.B8G8R8A8_UNorm,
                SampleDescription=new(1,0),Usage=ResourceUsage.Default,BindFlags=BindFlags.ShaderResource});
            tvView=new(device,tvTexture);tvWidth=picture.Width;tvHeight=picture.Height;
        }
        var handle=GCHandle.Alloc(picture.Pixels,GCHandleType.Pinned);
        try{context.UpdateSubresource(new SharpDX.DataBox(handle.AddrOfPinnedObject(),picture.Width*4,0),tvTexture);}
        finally{handle.Free();}
        tvVersion=picture.Version;
    }
    internal void ClearTv(){TvScreen=null;TvOpacity=0;}
    internal bool HasTvPicture=>tvTexture!=null;

    private void DrawTv(Matrix4x4 viewProjection,Vector3 eye)
    {
        if(TvScreen is not {} screen||TvOpacity<=0||tvView==null)return;
        if(Vector3.Dot(eye-screen.Center,screen.Normal)<=0)return;   // only from the room side
        if(tvVertex==null)
        {
            const string source="""
            cbuffer Tv:register(b0){row_major float4x4 worldViewProjection;float4 uvTransform;float4 fade;float4 ground;};
            Texture2D image:register(t0);SamplerState linearSampler:register(s0);
            struct Pixel {float4 position:SV_POSITION;float2 uv:TEXCOORD0;};
            Pixel VS(uint id:SV_VertexID){const float2 coords[6]={float2(0,0),float2(1,0),float2(0,1),float2(0,1),float2(1,0),float2(1,1)};Pixel p;p.uv=coords[id];p.position=mul(float4(p.uv.x-.5,.5-p.uv.y,0,1),worldViewProjection);return p;}
            float4 PS(Pixel p):SV_TARGET
            {
                float2 uv=(p.uv-.5)*uvTransform.xy+.5;
                bool inside=all(uv>=0)&&all(uv<=1);
                float3 color=inside?image.Sample(linearSampler,saturate(uv)).rgb:ground.rgb;
                float alpha=fade.x;
                if(fade.y>0)
                {
                    // The screen's superellipse outline, softened over about one pixel.
                    float2 q=max(abs(p.uv-.5)*2,1e-5);
                    float edge=pow(q.x,fade.y)+pow(q.y,fade.y);
                    alpha*=saturate((1-edge)/max(fwidth(edge),1e-5));
                }
                return float4(color,alpha);
            }
            """;
            using var vs=ShaderBytecode.Compile(source,"VS","vs_5_0");using var ps=ShaderBytecode.Compile(source,"PS","ps_5_0");
            tvVertex=new(device,vs);tvPixel=new(device,ps);
            tvConstants=new(device,Marshal.SizeOf<TvConstants>(),ResourceUsage.Default,BindFlags.ConstantBuffer,CpuAccessFlags.None,ResourceOptionFlags.None,0);
            tvDepth=new(device,new DepthStencilStateDescription{IsDepthEnabled=false,DepthWriteMask=DepthWriteMask.Zero});
            tvSampler=new(device,new SamplerStateDescription{Filter=Filter.MinMagMipLinear,AddressU=TextureAddressMode.Clamp,AddressV=TextureAddressMode.Clamp,AddressW=TextureAddressMode.Clamp,MaximumLod=float.MaxValue});
        }
        var values=new TvConstants{WorldViewProjection=screen.QuadWorld()*viewProjection,Uv=FitTransform(TvFit,screen.Width/screen.Height,tvWidth/(float)tvHeight),Fade=new(Math.Clamp(TvOpacity,0,1),screen.Exponent,0,0),Ground=new(screen.Ground,1)};
        context.UpdateSubresource(ref values,tvConstants);
        context.OutputMerger.SetDepthStencilState(tvDepth);context.OutputMerger.SetBlendState(blend);
        context.InputAssembler.InputLayout=null;context.InputAssembler.PrimitiveTopology=PrimitiveTopology.TriangleList;
        context.VertexShader.Set(tvVertex);context.VertexShader.SetConstantBuffer(0,tvConstants);
        context.PixelShader.Set(tvPixel);context.PixelShader.SetConstantBuffer(0,tvConstants);context.PixelShader.SetShaderResource(0,tvView);context.PixelShader.SetSampler(0,tvSampler);
        context.Draw(6,0);
        context.PixelShader.SetShaderResource(0,null);context.OutputMerger.SetBlendState(null);context.OutputMerger.SetDepthStencilState(solidDepth);
        // Restore the scene pipeline for anything drawn afterwards.
        context.InputAssembler.InputLayout=layout;context.VertexShader.Set(vertexShader);context.PixelShader.Set(pixelShader);
        context.VertexShader.SetConstantBuffer(0,constants);context.PixelShader.SetConstantBuffer(0,constants);
        context.PixelShader.SetSampler(0,textureSampler);
    }

    /// <summary>Scale applied to centred screen UVs so the picture keeps its shape: Contain letterboxes on
    /// black, Cover crops, Stretch fills (WPF Uniform / UniformToFill / Fill).</summary>
    internal static Vector4 FitTransform(TvPictureFit fit,float screenAspect,float pictureAspect)
    {
        if(fit==TvPictureFit.Stretch||!(screenAspect>0)||!(pictureAspect>0))return new(1,1,0,0);
        float ratio=pictureAspect/screenAspect;   // > 1: the picture is wider than the screen
        bool widthLimits=fit==TvPictureFit.Contain?ratio>1:ratio<1;
        return widthLimits?new(1,ratio,0,0):new(1/ratio,1,0,0);
    }

    private void DisposeTv(){tvView?.Dispose();tvTexture?.Dispose();tvSampler?.Dispose();tvDepth?.Dispose();tvConstants?.Dispose();tvPixel?.Dispose();tvVertex?.Dispose();}
}
