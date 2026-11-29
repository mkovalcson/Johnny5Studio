using System.Numerics;
using System.Text.Json;

namespace Johnny5VR;

// The editor's URDF TV Front / TV Show / URDF TV Return commands, read from the same JSON and
// evaluated with the same timeline rules (Johnny5Studio ServoAnimator/UrdfTv.cs: TvTimeline).
internal sealed record TvFrontSettings(double Seconds,double Fill,string Screen)
{
    internal const string DefaultScreen="backdrop_tv_screen_link";
    internal static TvFrontSettings Read(string text)
    {
        using var doc=JsonDocument.Parse(string.IsNullOrWhiteSpace(text)?"{}":text);var r=doc.RootElement;
        var s=new TvFrontSettings(r.Number("seconds",3),r.Number("fill",.85),r.Text("screen",DefaultScreen));
        if(!double.IsFinite(s.Seconds)||s.Seconds<0||s.Seconds>30)throw new InvalidDataException("URDF TV Front seconds must be between 0 and 30.");
        if(!double.IsFinite(s.Fill)||s.Fill<.2||s.Fill>1)throw new InvalidDataException("URDF TV Front fill must be between 0.2 and 1.");
        if(string.IsNullOrWhiteSpace(s.Screen))throw new InvalidDataException("URDF TV Front needs a screen link.");
        return s;
    }
}
internal static class TvReturnSettings
{
    internal static double ReadSeconds(string text)
    {
        using var doc=JsonDocument.Parse(string.IsNullOrWhiteSpace(text)?"{}":text);double seconds=doc.RootElement.Number("seconds",3);
        if(!double.IsFinite(seconds)||seconds<0||seconds>30)throw new InvalidDataException("URDF TV Return seconds must be between 0 and 30.");
        return seconds;
    }
}
internal enum TvPictureFit{Contain,Cover,Stretch}
internal sealed record TvShowSettings(string Path,TvPictureFit Fit,double StartSeconds,double DurationSeconds,bool Loop,double Volume)
{
    internal static readonly string[] ImageExtensions={".png",".jpg",".jpeg",".bmp",".gif",".tif",".tiff"};
    internal static readonly string[] VideoExtensions={".mp4",".m4v",".mov",".wmv",".avi",".asf"};
    internal bool IsBlank=>string.IsNullOrWhiteSpace(Path);
    internal bool IsVideo=>VideoExtensions.Contains(System.IO.Path.GetExtension(Path??"").ToLowerInvariant());
    internal static TvShowSettings Read(string text)
    {
        using var doc=JsonDocument.Parse(string.IsNullOrWhiteSpace(text)?"{}":text);var r=doc.RootElement;
        var fit=Enum.TryParse<TvPictureFit>(r.Text("fit","Contain"),true,out var f)?f:throw new InvalidDataException("TV Show fit must be Contain, Cover or Stretch.");
        var s=new TvShowSettings(r.Text("path"),fit,r.Number("startSeconds"),r.Number("durationSeconds"),r.Flag("loop"),r.Number("volume",100));
        if(!double.IsFinite(s.StartSeconds)||s.StartSeconds<0)throw new InvalidDataException("TV Show startSeconds must be zero or more.");
        if(!double.IsFinite(s.DurationSeconds)||s.DurationSeconds<0)throw new InvalidDataException("TV Show durationSeconds must be zero or more.");
        if(!double.IsFinite(s.Volume)||s.Volume<0||s.Volume>100)throw new InvalidDataException("TV Show volume must be between 0 and 100.");
        if(!s.IsBlank)
        {
            string ext=System.IO.Path.GetExtension(s.Path).ToLowerInvariant();
            if(!ImageExtensions.Contains(ext)&&!VideoExtensions.Contains(ext))throw new InvalidDataException("TV Show supports images and videos only.");
        }
        return s;
    }
}

/// <summary>What the TV shows at one playback instant. <see cref="FrontTime"/> identifies the TV Front in effect.</summary>
internal sealed record TvPlaybackState(double Weight,TvFrontSettings? Front,double FrontTime,bool Arrived,TvShowSettings? Show,double MediaSeconds,double Opacity)
{
    internal static readonly TvPlaybackState Inactive=new(0,null,double.NaN,false,null,0,0);
    internal bool Active=>Weight>0&&Front!=null;
}

internal static class TvPlayback
{
    internal const double FadeSeconds=.3;
    internal static bool IsTvCommand(string servo)=>servo is "TvFront" or "TvReturn" or "TvShow";
    internal static double Smooth(double t){t=Math.Clamp(t,0,1);return t*t*(3-2*t);}

    /// <summary>Port of the editor's stateless TvTimeline.StateAt over the VR Player's effect cues.</summary>
    internal static TvPlaybackState StateAt(IEnumerable<EffectCue> effects,double cursor)
    {
        var list=effects.Where(c=>c.Time<=cursor+1e-9&&IsTvCommand(c.Servo)).OrderBy(c=>c.Time).ToList();
        double segStart=double.NegativeInfinity,segFrom=0,segTo=0,segSeconds=0;
        double Weight(double at)=>segSeconds<=0?(at>=segStart?segTo:segFrom):segFrom+(segTo-segFrom)*Smooth((at-segStart)/segSeconds);
        TvFrontSettings? front=null;double frontTime=double.NaN,frontArrival=double.NaN,returnTime=double.NaN,weightAtReturn=0;bool returning=false;
        foreach(var c in list.Where(c=>c.Servo is "TvFront" or "TvReturn"))
        {
            double at=c.Time,current=Weight(at);
            try
            {
                if(c.Servo=="TvFront")
                {
                    var f=TvFrontSettings.Read(c.Text);
                    front=f;frontTime=at;returning=false;
                    segStart=at;segFrom=current;segTo=1;segSeconds=f.Seconds*(1-current);
                    frontArrival=at+segSeconds;
                }
                else if(front!=null)
                {
                    double seconds=TvReturnSettings.ReadSeconds(c.Text);
                    returning=true;returnTime=at;weightAtReturn=current;
                    segStart=at;segFrom=current;segTo=0;segSeconds=seconds*current;
                }
            }
            catch(Exception ex) when(ex is JsonException or InvalidDataException){/* invalid settings are ignored during playback, as in the editor */}
        }
        double weight=Weight(cursor);
        if(front==null||weight<=0)return TvPlaybackState.Inactive;
        double arrival=returning?double.NaN:segStart+Math.Max(0,segSeconds);
        bool arrived=!returning&&cursor>=arrival-1e-9;
        double opacity=arrived?Math.Clamp((cursor-arrival)/FadeSeconds,0,1)
            :returning&&weightAtReturn>=1?Math.Clamp(1-(cursor-returnTime)/FadeSeconds,0,1):0;
        TvShowSettings? show=null;double media=0;
        var showCue=list.LastOrDefault(c=>c.Servo=="TvShow"&&c.Time>=frontTime-1e-9);
        if(showCue!=null)
        {
            // Media time counts from when the show is visible: the later of the command and the arrival.
            try{show=TvShowSettings.Read(showCue.Text);media=cursor-Math.Max(showCue.Time,frontArrival)+show.StartSeconds;}
            catch(Exception ex) when(ex is JsonException or InvalidDataException){show=null;}
        }
        return new(weight,front,frontTime,arrived,show,media,show==null||show.IsBlank?0:opacity);
    }

    /// <summary>Video position to show, given its duration (null while unknown): wraps when looping, otherwise holds the end.</summary>
    internal static (double Position,bool Ended) VideoPosition(TvShowSettings show,double seconds,double? duration)
    {
        bool capped=show.DurationSeconds>0&&seconds-show.StartSeconds>=show.DurationSeconds-1e-9;
        if(capped){seconds=show.StartSeconds+show.DurationSeconds;if(show.Loop)seconds=Math.BitDecrement(seconds);}
        bool ended=capped||(!show.Loop&&duration is >0&&seconds>=duration.Value);
        seconds=Math.Max(0,seconds);
        if(duration is >0)seconds=show.Loop?seconds%duration.Value:Math.Min(seconds,duration.Value);
        return(seconds,ended);
    }
}

/// <summary>A flat box screen in VR world space (Y up). Port of the editor's TvScreen.FromBoxCorners.</summary>
internal sealed record TvScreenGeometry(Vector3 Center,Vector3 Normal,Vector3 Right,Vector3 Up,float Width,float Height)
{
    /// <summary>Superellipse exponent of the screen face's outline (|x/a|^n + |y/b|^n = 1); 0 = square corners.</summary>
    internal float Exponent {get;init;}
    /// <summary>The margin colour around a letterboxed picture: black on a TV, white on a whiteboard.</summary>
    internal Vector3 Ground {get;init;}
    internal static TvScreenGeometry? FromBoxCorners(IReadOnlyList<Vector3> corners,Vector3 viewer)
    {
        if(corners.Count<8)return null;
        var c0=corners[0];
        var edges=corners.Skip(1).Select(p=>p-c0).Where(v=>v.Length()>1e-7f).OrderBy(v=>v.Length()).ToList();
        var axes=new List<Vector3>();
        foreach(var e in edges)
        {
            if(axes.All(a=>MathF.Abs(Vector3.Dot(Vector3.Normalize(a),Vector3.Normalize(e)))<.2f))axes.Add(e);
            if(axes.Count==3)break;
        }
        if(axes.Count<3)return null;
        var center=corners.Aggregate(Vector3.Zero,(s,p)=>s+p)/corners.Count;
        var thin=axes.OrderBy(a=>a.Length()).First();
        var normal=Vector3.Normalize(thin);
        if(Vector3.Dot(viewer-center,normal)<0)normal=-normal;
        var inPlane=axes.Where(a=>a!=thin).ToList();
        var up=inPlane.OrderByDescending(a=>MathF.Abs(Vector3.Normalize(a).Y)).First();
        var side=inPlane.First(a=>a!=up);
        var upDirection=Vector3.Normalize(up);if(upDirection.Y<0)upDirection=-upDirection;
        var right=Vector3.Normalize(Vector3.Cross(upDirection,normal));   // the viewer's right when facing the screen
        return new(center+normal*(thin.Length()/2),normal,right,upDirection,side.Length(),up.Length());
    }
    /// <summary>Distance from the face at which the screen fills <paramref name="fill"/> of a view.</summary>
    internal float FitDistance(double tanHalfHorizontal,double aspect,double fill)
    {
        double tanHalfVertical=tanHalfHorizontal/aspect;
        return (float)Math.Max(Width/(2*fill*tanHalfHorizontal),Height/(2*fill*tanHalfVertical));
    }
    /// <summary>Row-vector world matrix for a unit quad (x right, y up, facing +Z toward the room) on the face.</summary>
    internal Matrix4x4 QuadWorld(float lift=.001f)=>Matrix4x4.CreateScale(Width,Height,1)*new Matrix4x4(
        Right.X,Right.Y,Right.Z,0, Up.X,Up.Y,Up.Z,0, Normal.X,Normal.Y,Normal.Z,0, Center.X+Normal.X*lift,Center.Y+Normal.Y*lift,Center.Z+Normal.Z*lift,1);
}
