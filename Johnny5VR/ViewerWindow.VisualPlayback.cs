using System.Numerics;
using ServoAnimator;
namespace Johnny5VR;
internal sealed partial class ViewerWindow
{
    private readonly TvVideoPlayer environmentVideo=new();private string environmentMediaKey="",lcdMediaKey="";private TvPicture? environmentPicture;
    private string PlaybackSceneKey()=>PlaybackEnvironment.Key(player.Current,player.Position);
    private void UpdateVisualPlayback(AnimationRig rig)
    {
        if(scene==null||renderer==null)return;
        var cues=previewEffects??player.Effects;double time=previewEffects!=null?effectClock.Elapsed.TotalSeconds:player.Position;
        renderer.BeamState=BeamPlayback.At(cues,time);
        if(scene.LcdVertices.Length>0)
        {
            string text=cues.LastOrDefault(c=>c.Servo=="LcdShow"&&c.Time<=time)?.Text??"{\"text\":\"If you can read this, you should have asked me out on a date first!\"}";
            string key=settings.ConfigFolder+"|"+text;
            if(key!=lcdMediaKey){renderer.SetMediaPicture("lcd",LcdSettings.Read(text).Picture(settings.ConfigFolder));lcdMediaKey=key;}
            renderer.SetMediaGeometry("lcd",scene.LcdVertices,rig.Palette,renderer.BeamState.Visible);
        }
        else renderer.HideMedia("lcd");
        var bg=settings.PlaybackEnvironment;
        if(bg==null||bg.BackgroundMode is UrdfBackgroundMode.Urdf3D or UrdfBackgroundMode.Studio)
        {renderer.HideMedia("environment");environmentVideo.Stop();environmentMediaKey="";return;}
        string keyBg=bg.BackgroundMode==UrdfBackgroundMode.Color?"color:"+bg.BackgroundColor:LibraryJson.Resolve(settings.ConfigFolder,bg.BackgroundImage);
        bool video=TvShowSettings.VideoExtensions.Contains(Path.GetExtension(keyBg).ToLowerInvariant());
        if(keyBg!=environmentMediaKey)
        {
            environmentVideo.Stop();environmentPicture=null;environmentMediaKey=keyBg;
            if(bg.BackgroundMode==UrdfBackgroundMode.Color)
            {var c=ColorTranslator.FromHtml(bg.BackgroundColor);environmentPicture=new(1,1,[c.B,c.G,c.R,255],TvImage.NextVersion());}
            else if(!video)environmentPicture=TvImage.Load(keyBg);
            if(environmentPicture!=null)renderer.SetMediaPicture("environment",environmentPicture);
        }
        double elapsed=Math.Max(0,player.Position-settings.EnvironmentTime);
        if(video)
        {
            environmentVideo.Sync(keyBg,new(keyBg,TvPictureFit.Cover,0,0,true,100),elapsed,player.Running,true);
            if(environmentVideo.TakePicture() is {} picture){environmentPicture=picture;renderer.SetMediaPicture("environment",picture);}
            if(environmentVideo.Error!="")throw new InvalidDataException("Backdrop video: "+environmentVideo.Error);
        }
        float pictureAspect=environmentPicture==null?16f/9:environmentPicture.Width/(float)environmentPicture.Height;
        renderer.SetMediaGeometry("environment",EnvironmentVertices(scene,bg,elapsed,pictureAspect));
    }
    internal static Vertex[] EnvironmentVertices(SceneData scene,UrdfPresentationSettings background,double seconds,float pictureAspect)
    {
        // A world-fixed scenic wall; head tracking never rotates or translates the picture with the viewer.
        var transform=scene.PropsPlacement;Vector3 P(float y,float z)=>Vector3.Transform(new(-7,y,z),transform);
        var points=new[]{P(-12,8),P(12,8),P(-12,-1),P(-12,-1),P(12,8),P(12,-1)};
        var uv=new[]{new Vector2(0,0),new(1,0),new(0,1),new(0,1),new(1,0),new(1,1)};
        Vector4 fit=Renderer.FitTransform(background.ImageLayout==UrdfImageLayout.Stretch?TvPictureFit.Stretch:TvPictureFit.Cover,24f/9,pictureAspect);
        float zoom=1,panX=0,panY=0;
        if(background.BackgroundMode==UrdfBackgroundMode.MovingImage)
        {
            double phase=seconds*Math.Clamp(background.BackgroundMotionSpeed,.05,10)/Math.Max(1,background.BackgroundTargetSeconds);
            zoom=(float)((background.BackgroundZoomMinimum+(background.BackgroundZoomMaximum-background.BackgroundZoomMinimum)*(.5-.5*Math.Cos(phase)))/100);
            float pan=(float)(background.BackgroundPanAmount/100);panX=(float)Math.Sin(phase*.73)*pan*.15f;panY=(float)Math.Sin(phase*.41)*pan*.1f;
        }
        if(background.ImageLayout==UrdfImageLayout.Tile)fit=new(4,2,0,0);
        return points.Select((p,i)=>new Vertex(p,Vector3.UnitZ,Vector4.One){UV=(uv[i]-new Vector2(.5f))*new Vector2(fit.X,fit.Y)/Math.Max(.01f,zoom)+new Vector2(.5f+panX,.5f+panY)}).ToArray();
    }
    private IEnumerable<FlyingBolt> BeamParticles()
    {
        var state=renderer?.BeamState??default;if(!state.Active||state.Settings?.Particles!=true||scene?.Rig==null)yield break;
        Vector3 floor=Vector3.Transform(scene.RobotWorldAnchor,scene.Rig.Palette[1]);float height=scene.RobotHeightMetres;
        for(int i=0;i<90;i++)
        {
            float phase=(float)((i*.61803398875+state.Progress*2)%1),angle=i*2.39996f;
            var p=floor+new Vector3(MathF.Cos(angle)*.38f,(state.Settings.In?1-phase:phase)*height,MathF.Sin(angle)*.38f);
            var color=new Vector4(.45f,.78f,1,state.Glow*.7f);yield return new(p,p+Vector3.UnitY*.025f,color,0,p);
        }
    }
}

