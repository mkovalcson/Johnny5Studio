using Color=System.Windows.Media.Color;
using System.Numerics;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using ServoAnimator;

namespace Johnny5VR;

internal sealed record VrPropDraw(string Id,VrPropAsset Asset,UrdfPropPlacement Placement,Matrix4x4 World);
internal sealed record VrPropPlaybackFrame(IReadOnlyList<VrPropDraw> Props,IReadOnlyList<UrdfInkStroke> Ink,Matrix4x4 RoomToWorld);

internal sealed class VrPropPlayback
{
    private readonly string root;
    private readonly PlaybackSequence sequence;
    private readonly UrdfPropTimeline timeline;
    private readonly Matrix4x4 roomToWorld;
    private readonly AnimationRig sampler;
    private readonly UrdfStageSettings? stage;
    private readonly Dictionary<string,VrPropAsset> assets=new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<(double,UrdfPropAnchor),Matrix3D> hands=[];
    private readonly bool hasMarkers;
    private Func<double,Dictionary<string,(double Value,double Stamp,string Servo)>> poseAt;
    private SecondaryMotionPath travel;
    private UrdfInkRecorder ink=new();
    private AnimationRig? currentRig;
    private double currentTime=double.NaN;
    internal IEnumerable<VrPropAsset> Assets=>assets.Values;
    internal IEnumerable<UrdfPropPlacement> Placements=>sequence.PropCues.Select(c=>c.Cue.Placement);
    internal IEnumerable<(VrPropAsset Asset,UrdfPropPlacement Placement)> Models=>Placements.Select(p=>(Asset(p),p));
    internal double InkSampledTo=>ink.SampledTo;
    internal int Epoch {get;private set;}

    internal VrPropPlayback(string root,PlaybackSequence sequence,SceneData scene,UrdfStageSettings? stage,
        Func<double,Dictionary<string,(double Value,double Stamp,string Servo)>> poseAt,int epoch)
    {
        this.root=root;this.sequence=sequence;this.stage=stage?.Clone();this.poseAt=poseAt;
        roomToWorld=scene.PropsPlacement;
        sampler=(scene.Rig??throw new InvalidDataException("Load a robot before playing props.")).PropSampler();
        timeline=new UrdfPropTimeline(sequence.PropCues);
        foreach(var placement in sequence.PropCues.Select(c=>c.Cue.Placement).Concat(stage?.Props??[]))Asset(placement);
        hasMarkers=assets.Values.Any(a=>a.Marker!=null);
        travel=new(sequence,poseAt(0),sampler.CasterRadius,sampler.CasterTrail);
        Reset(poseAt,epoch);
    }
    internal void Reset(Func<double,Dictionary<string,(double Value,double Stamp,string Servo)>> pose,int epoch)
    {
        poseAt=pose;Epoch=epoch;hands.Clear();currentRig=null;currentTime=double.NaN;
        travel=new(sequence,pose(0),sampler.CasterRadius,sampler.CasterTrail);
        double first=sequence.PropCues.Where(c=>Asset(c.Cue.Placement).Marker!=null).Select(c=>c.Time).DefaultIfEmpty(0).Min();
        ink=new UrdfInkRecorder(first);
    }
    private VrPropAsset Asset(UrdfPropPlacement placement)
    {
        string file=placement.Resolve(root);
        if(!assets.TryGetValue(file,out var asset))assets[file]=asset=new UrdfReader().LoadProp(file);
        return asset;
    }
    internal Matrix3D Place(UrdfPropPlacement placement)
    {
        var transform=UrdfPropTimeline.LocalPlacement(placement);
        return (placement.KeepOnFloor??UrdfPropDefaults.Read(root,placement.ModelFile).KeepOnFloor)?VrPropMath.Floor(placement,transform,Asset(placement).Bounds):transform;
    }
    private Matrix3D Hand(double time,UrdfPropAnchor anchor)
    {
        if(currentRig!=null&&Math.Abs(time-currentTime)<1e-9)return currentRig.PropHand(anchor,roomToWorld);
        if(hands.TryGetValue((time,anchor),out var hand))return hand;
        sampler.SetEffects(sequence.Effects,time);sampler.Apply(poseAt(time),travel.At(time));
        hand=sampler.PropHand(anchor,roomToWorld);
        if(hands.Count>8192)hands.Clear();hands[(time,anchor)]=hand;return hand;
    }
    private IEnumerable<UrdfWritingSurface> Surfaces(IEnumerable<(UrdfPropPlacement Placement,Matrix3D Transform)> props)
    {
        int index=0;
        foreach(var prop in stage?.Props??[])foreach(var surface in VrPropMath.Surfaces("scene"+(++index),Asset(prop),Place(prop)))yield return surface;
        index=0;
        foreach(var prop in props)foreach(var surface in VrPropMath.Surfaces("prop"+(++index)+":"+prop.Placement.ModelFile,Asset(prop.Placement),prop.Transform))yield return surface;
    }
    private Matrix3D Magnet(UrdfPropPlacement prop,Matrix3D transform,IEnumerable<(UrdfPropPlacement Placement,Matrix3D Transform)> others)
        =>UrdfWhiteboardMarkers.Stick(transform,Asset(prop).Marker,Surfaces(others));
    internal IReadOnlyList<UrdfPropFrame> FramesAt(double time)=>timeline.At(time,Hand,Place,(p,t)=>VrPropMath.Floor(p,t,Asset(p).Bounds),Magnet);
    private IEnumerable<(string Id,Point3D Nib,Color Color,IReadOnlyList<UrdfWritingSurface> Surfaces)> Nibs(IReadOnlyList<UrdfPropFrame> frames)
    {
        var markers=frames.Where(f=>Asset(f.Placement).Marker!=null).ToArray();
        if(markers.Length==0)return [];
        var surfaces=Surfaces(frames.Select(f=>(f.Placement,f.Transform))).ToArray();
        return markers.Select(f=>(f.Id,f.Transform.Transform(Asset(f.Placement).Marker!.Nib),UrdfWhiteboardMarkers.ColorFor(f.Placement,Asset(f.Placement).Marker), (IReadOnlyList<UrdfWritingSurface>)surfaces));
    }
    internal VrPropPlaybackFrame Update(double time,AnimationRig live,double budgetMs=2)
    {
        currentTime=time;currentRig=live;
        var frames=FramesAt(time);
        IReadOnlyList<UrdfInkStroke> strokes=[];
        if(hasMarkers)
        {
            bool caughtUp=ink.Extend(time,t=>Nibs(FramesAt(t)),budgetMs);
            if(!caughtUp)ink.ObserveLive(time,Nibs(frames));
            strokes=ink.Strokes(time);
        }
        return new(frames.Select(f=>new VrPropDraw(f.Id,Asset(f.Placement),f.Placement,VrPropMath.Native(f.Transform)*roomToWorld)).ToArray(),strokes,roomToWorld);
    }
}
