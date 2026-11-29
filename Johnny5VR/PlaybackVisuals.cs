using System.Numerics;
using System.Text.Json;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
namespace Johnny5VR;

internal sealed record LcdSettings(string Text,string Image,string Color,TvPictureFit Fit)
{
    internal static LcdSettings Read(string text)
    {
        using var doc=JsonDocument.Parse(string.IsNullOrWhiteSpace(text)?"{}":text);var r=doc.RootElement;
        var s=new LcdSettings(r.Text("text"),r.Text("image"),r.Text("color","#7CFFB2"),Enum.Parse<TvPictureFit>(r.Text("fit","Contain"),true));
        if(s.Text.Length>2000)throw new InvalidDataException("LCD text is too long.");
        _=ColorTranslator.FromHtml(s.Color);return s;
    }
    internal TvPicture Picture(string config)
    {
        using var bitmap=new Bitmap(576,1024,PixelFormat.Format32bppArgb);using(var g=Graphics.FromImage(bitmap))
        {
            g.Clear(System.Drawing.Color.FromArgb(2,9,5));
            if(Image!="")
            {
                using var image=System.Drawing.Image.FromFile(LibraryJson.Resolve(config,Image));
                float scale=Fit==TvPictureFit.Cover?Math.Max(576f/image.Width,1024f/image.Height):Math.Min(576f/image.Width,1024f/image.Height);
                var size=Fit==TvPictureFit.Stretch?new SizeF(576,1024):new SizeF(image.Width*scale,image.Height*scale);
                g.DrawImage(image,(576-size.Width)/2,(1024-size.Height)/2,size.Width,size.Height);
            }
            else if(Text!="")
            {
                float size=80;Font font=new("Segoe UI",size,FontStyle.Bold,GraphicsUnit.Pixel);
                var box=new RectangleF(24,24,528,976);var format=new StringFormat{Alignment=StringAlignment.Center,LineAlignment=StringAlignment.Center};
                while(size>10&&g.MeasureString(Text,font,528,format).Height>976){font.Dispose();font=new("Segoe UI",size-=2,FontStyle.Bold,GraphicsUnit.Pixel);}
                using(font)using(var brush=new SolidBrush(ColorTranslator.FromHtml(Color)))g.DrawString(Text,font,brush,box,format);
            }
        }
        var bits=bitmap.LockBits(new(0,0,576,1024),ImageLockMode.ReadOnly,PixelFormat.Format32bppArgb);
        try{var bytes=new byte[576*1024*4];for(int y=0;y<1024;y++)Marshal.Copy(bits.Scan0+y*bits.Stride,bytes,y*576*4,576*4);return new(576,1024,bytes,TvImage.NextVersion());}
        finally{bitmap.UnlockBits(bits);}
    }
}
internal sealed record BeamSettings(bool In,double Seconds,bool Particles,string Sound,double Volume)
{
    internal static BeamSettings Read(string text)
    {
        using var doc=JsonDocument.Parse(string.IsNullOrWhiteSpace(text)?"{}":text);var r=doc.RootElement;
        string direction=r.Text("direction","In");if(direction is not ("In" or "Out"))throw new InvalidDataException("Unknown beam direction.");
        double seconds=r.Number("seconds",3.5),volume=r.Number("volume",100);
        if(!double.IsFinite(seconds)||seconds<.5||seconds>20||!double.IsFinite(volume)||volume<0||volume>100)throw new InvalidDataException("Invalid beam timing or volume.");
        return new(direction=="In",seconds,r.Get("particles").ValueKind!=JsonValueKind.False,r.Text("sound","default"),volume);
    }
}
internal readonly record struct BeamPlayback(float Visible,float Glow,bool Active,BeamSettings? Settings,double Start,double Progress)
{
    internal static BeamPlayback At(EffectCue[] cues,double time)
    {
        var beams=cues.Where(c=>c.Servo=="UrdfBeam").OrderBy(c=>c.Time).ToArray();
        var latest=beams.LastOrDefault(c=>c.Time<=time+1e-9);
        if(latest==null)return new(beams.Length>0&&BeamSettings.Read(beams[0].Text).In?0:1,0,false,null,0,0);
        var s=BeamSettings.Read(latest.Text);double p=Math.Clamp((time-latest.Time)/s.Seconds,0,1),materialized=s.In?p:1-p;
        float visible=(float)TvPlayback.Smooth(Math.Clamp((materialized-.25)/.5,0,1));
        return new(visible,p<1?(float)Math.Sin(Math.PI*p):0,p<1,s,latest.Time,p);
    }
}
internal static class PlaybackEnvironment
{
    internal static bool IsCommand(string name)=>name is "URDFBackground" or "LoadBackdrop";
    internal static string Key(PlaybackSequence? sequence,double time)=>sequence==null?"":sequence.File+"@"+sequence.Effects.Count(c=>IsCommand(c.Servo)&&c.Time<=time+1e-9);
    internal static (ServoAnimator.UrdfPresentationSettings Background,double Time,double PlacementTime) Resolve(string config,ServoAnimator.UrdfPresentationSettings initial,IEnumerable<EffectCue> cues,double time)
    {
        var current=ServoAnimator.BackdropCommand.Read(new ServoAnimator.BackdropCommand{Background=initial}.ToJson());double stamp=0,placement=double.NegativeInfinity;
        foreach(var cue in cues.Where(c=>IsCommand(c.Servo)&&c.Time<=time+1e-9).OrderBy(c=>c.Time).ThenBy(c=>c.Servo=="URDFBackground"?1:0))
        {
            var stored=ServoAnimator.BackdropCommand.Read(cue.Text);
            var incoming=stored.SceneFile==""?stored:ServoAnimator.ConfigurationStore.ReadScene(config,stored.SceneFile).Settings??throw new InvalidDataException("Saved scene has no settings");
            var apply=stored.Apply??(cue.Servo=="URDFBackground"?new ServoAnimator.SceneApplyOptions{Props=stored.Background?.Stage?.Props!=null}:ServoAnimator.SceneApplyOptions.Full);
            apply.Camera=false;current=ServoAnimator.SceneSettings.Merge(current,incoming,apply);if(apply.Background)stamp=cue.Time;if(apply.Placement)placement=cue.Time;
        }
        return(current.Background,stamp,placement);
    }
}

internal sealed class VrEnvironmentPoses
{
    private readonly List<(double Time,ServoAnimator.UrdfStageSettings Stage,double Placement)> states=[];
    internal VrEnvironmentPoses(string root,ServoAnimator.UrdfPresentationSettings initial,IEnumerable<EffectCue> cues)
    {
        states.Add((double.NegativeInfinity,initial.Stage??new(),double.NegativeInfinity));
        var all=cues.ToArray();foreach(double time in all.Where(c=>PlaybackEnvironment.IsCommand(c.Servo)).Select(c=>c.Time).Distinct().Order())
        {var state=PlaybackEnvironment.Resolve(root,initial,all,time);states.Add((time,state.Background.Stage??new(),state.PlacementTime));}
    }
    internal void ApplyPose(double time,Dictionary<string,(double Value,double Stamp,string Servo)> pose)
    {
        var state=states.Last(s=>s.Time<=time+1e-9);
        foreach(var (servo,value) in new[]{("URDFStageX",state.Stage.RobotX*100),("URDFStageY",state.Stage.RobotY*100),("URDFStageHeading",state.Stage.HeadingDegrees)})
        {string key="servo:"+servo;if(!pose.TryGetValue(key,out var old)||old.Stamp<state.Placement)pose[key]=(value,state.Placement,servo);}
    }
}

