#nullable enable
using System.IO;
using System.IO.Compression;
using System.Text.Json;
using System.Text.Json.Serialization;
using ServoAnimator;
namespace Johnny5.VrBridge;

internal sealed class BufferedFollowProfile
{
    public ServoConfiguration Servos {get;set;}=new();
    public UrdfConfiguration Configuration {get;set;}=new();
    public Dictionary<string,BodyMotionSetting> Bodies {get;set;}=[];
    public Dictionary<string,double> Velocities {get;set;}=[];
    public Dictionary<string,BufferedPulseLimit> Pulses {get;set;}=[];
    public Dictionary<string,float> Values {get;set;}=[];
    public Dictionary<string,float[]> Bounds {get;set;}=[];
}
internal sealed record BufferedPulseLimit(double Minus,double Zero,double Plus,double Increasing,double Decreasing)
{
    internal double Advance(double before,double direction,double seconds)
    {
        double Pulse(double value)=>value<0?Zero+(-value/100)*(Minus-Zero):Zero+(value/100)*(Plus-Zero);
        double from=Pulse(before),to=Pulse(direction>0?100:-100),rate=to>=from?Increasing:Decreasing;
        double pulse=from+Math.Sign(to-from)*Math.Min(Math.Abs(to-from),Math.Max(0,rate*seconds));
        bool negative=(Minus<Zero)?pulse<Zero:pulse>Zero;
        double value=negative?-100*(pulse-Zero)/(Math.Abs(Minus-Zero)<1e-9?1:Minus-Zero):100*(pulse-Zero)/(Math.Abs(Plus-Zero)<1e-9?1:Plus-Zero);
        return Math.Clamp(value,-100,100);
    }
}
internal sealed class BufferedFollowLimiter
{
    private readonly BufferedFollowProfile profile;
    internal Dictionary<string,float> Values {get;}
    internal BufferedFollowLimiter(BufferedFollowProfile profile){this.profile=profile;Values=new(profile.Values);}
    private double BodyAngle(string key)=>profile.Bodies[key].Map(Values.GetValueOrDefault(key),BodyControlCatalog.Find(Enum.Parse<ServoNames>(key)));
    internal Dictionary<string,float> Step(VrMotionBatch batch,double elapsed,VrRecordingTracks tracks)
    {
        if(!double.IsFinite(elapsed)||elapsed<0||batch.Targets.Values.Any(v=>!float.IsFinite(v)))throw new InvalidDataException("Invalid buffered motion sample.");
        double dt=Math.Min(elapsed,.05);var result=new Dictionary<string,float>();
        bool Owns(string key)=>VrRecordingSelection.Owns(tracks,key);
        double Speed(string key)=>FollowSpeedCatalog.Value(batch.Speeds,key);
        (double Nod,double Tilt) Neck(double targetNod,double targetTilt,double duration)
        {
            double nod=Values.GetValueOrDefault("NeckNodUp"),tilt=Values.GetValueOrDefault("NeckTiltRight");
            var before=NeckMix.Pistons(profile.Servos,nod,tilt);var target=NeckMix.Pistons(profile.Servos,targetNod,targetTilt);
            double Limit(string key,double value,double requested)
            {if(!profile.Pulses.TryGetValue(key,out var axis))return value;double allowed=axis.Advance(value,Math.Sign(requested-value),duration);return value+Math.Clamp(requested-value,-Math.Abs(allowed-value),Math.Abs(allowed-value));}
            return NeckMix.Decompose(profile.Servos,Limit("NeckTiltLeft",before.Left,target.Left),Limit("NeckTiltRight",before.Right,target.Right));
        }
        (double Nod,double Tilt) neck=(0,0);
        bool hasNeck=Owns("NeckNodUp")&&batch.Targets.ContainsKey("NeckNodUp")&&batch.Targets.ContainsKey("NeckTiltRight");
        if(hasNeck)
        {
            if(!NeckMix.IsComplementary(profile.Servos))throw new InvalidOperationException("Neck piston gang directions must be complementary.");
            double nod=batch.Targets["NeckNodUp"],tilt=batch.Targets["NeckTiltRight"],ns=Speed("NeckNodUp"),ts=Speed("NeckTiltRight");
            if(ns==1&&ts==1)neck=Neck(nod,tilt,dt);
            else{var n=Neck(nod,Values.GetValueOrDefault("NeckTiltRight"),dt*ns);var t=Neck(Values.GetValueOrDefault("NeckNodUp"),tilt,dt*ts);neck=Neck(n.Nod,t.Tilt,dt*Math.Max(ns,ts));}
        }
        bool wait=false;
        if(batch.Targets.TryGetValue("B_NeckLift",out float requestedLift)&&profile.Bodies.TryGetValue("B_NeckLift",out var lift))
        {
            var definition=BodyControlCatalog.Find(ServoNames.B_NeckLift);double reachable=lift.Map(lift.CommandForAngle(definition.MinRadians,definition),definition);
            wait=FollowNeutralMapper.WaitForNeck(requestedLift,BodyAngle("B_NeckLift"),reachable);
        }
        foreach(var (key,target) in batch.Targets)
        {
            if(!Owns(key))continue;if(!profile.Bounds.TryGetValue(key,out var bounds))throw new InvalidDataException("Unknown buffered control: "+key);
            double before=Values.GetValueOrDefault(key),value;
            if(profile.Bodies.TryGetValue(key,out var setting))
            {
                var definition=BodyControlCatalog.Find(Enum.Parse<ServoNames>(key));double angle=BodyAngle(key),requested=target;
                if(wait&&key is "B_ChestTilt" or "B_WaistLean")requested=Math.Min(requested,angle);
                double rate=Math.Min(profile.Velocities.GetValueOrDefault(key,1e12),batch.MaximumDegreesPerSecond*Math.PI/180)*Speed(key);
                value=setting.CommandForAngle(angle+Math.Clamp(requested-angle,-rate*dt,rate*dt),definition);
            }
            else if(key is "URDFStageX" or "URDFStageY" or "URDFStageHeading")
            {double rate=(key=="URDFStageHeading"?90:80)*1.25*Speed(key);value=before+Math.Clamp(target-before,-rate*dt,rate*dt);}
            else if(key is "NeckNodUp" or "NeckTiltRight")value=key=="NeckNodUp"?neck.Nod:neck.Tilt;
            else if(key=="NeckTurn"&&profile.Pulses.TryGetValue(key,out var axis))
            {double allowed=axis.Advance(before,Math.Sign(target-before),dt*Speed(key));value=before+Math.Clamp(target-before,-Math.Abs(allowed-before),Math.Abs(allowed-before));}
            else continue;
            result[key]=(float)Math.Clamp(value,bounds[0],bounds[1]);
        }
        foreach(var value in result)Values[value.Key]=value.Value;return result;
    }
}
internal sealed class BufferedSession
{
    public string Id {get;set;}="";public string Token {get;set;}="";public string Model {get;set;}="";public string DocumentJson {get;set;}="";
    public double Start {get;set;}public double Duration {get;set;}public VrRecordingTracks Tracks {get;set;}
    public BufferedFollowProfile Profile {get;set;}=new();public VrPoseState Pose {get;set;}=new("",0,false,0,"","",[]);
    public UrdfPresentationSettings Background {get;set;}=new();
}
internal sealed record BufferedFrame(double Seconds,float[] Values);
internal sealed class BufferedRequest
{
    public string Action {get;set;}="";public string Id {get;set;}="";public string Token {get;set;}="";public bool Overdub {get;set;}public int PlayerProcess {get;set;}
    public VrRecordingTracks Tracks {get;set;}public string[] Keys {get;set;}=[];public BufferedFrame[] Frames {get;set;}=[];
    public long OriginTick {get;set;}public double Duration {get;set;}
}
internal sealed class BufferedReply
{
    public string Error {get;set;}="";public BufferedSession? Session {get;set;}public long AudioTick {get;set;}public string Message {get;set;}="";
}
internal static class BufferedWire
{
    internal const int MaximumPacket=128*1024*1024,MaximumFrames=180000;
    internal static readonly JsonSerializerOptions Options=new(){PropertyNameCaseInsensitive=true,Converters={new JsonStringEnumConverter()}};
    internal static byte[] Encode<T>(T value)
    {
        using var memory=new MemoryStream();using(var gzip=new GZipStream(memory,CompressionLevel.Fastest,true))JsonSerializer.Serialize(gzip,value,Options);
        if(memory.Length>MaximumPacket)throw new InvalidDataException("Buffered recording packet is too large.");return memory.ToArray();
    }
    internal static T Decode<T>(byte[] data)
    {if(data.Length>MaximumPacket)throw new InvalidDataException("Buffered recording packet is too large.");using var memory=new MemoryStream(data);using var gzip=new GZipStream(memory,CompressionMode.Decompress);return JsonSerializer.Deserialize<T>(gzip,Options)??throw new InvalidDataException("Empty buffered recording packet.");}
    internal static byte[] Read(BinaryReader reader){int length=SceneWire.Count(reader,MaximumPacket);var bytes=reader.ReadBytes(length);if(bytes.Length!=length)throw new EndOfStreamException();return bytes;}
    internal static void Write(BinaryWriter writer,byte[] data){writer.Write(data.Length);writer.Write(data);writer.Flush();}
    internal static void Validate(BufferedSession session,BufferedRequest request)
    {
        if(request.Id!=session.Id||request.Keys.Length is <1 or >128||request.Keys.Distinct().Count()!=request.Keys.Length||request.Frames.Length is <2 or >MaximumFrames||!double.IsFinite(request.Duration)||request.Duration<=0||request.Duration>session.Duration+.05)throw new InvalidDataException("Invalid buffered recording dimensions.");
        foreach(string key in request.Keys)if(!session.Profile.Bounds.ContainsKey(key)||!VrRecordingSelection.Owns(session.Tracks,key))throw new InvalidDataException("Unarmed buffered recording channel.");
        double previous=-1;foreach(var frame in request.Frames)
        {
            if(!double.IsFinite(frame.Seconds)||frame.Seconds<0||frame.Seconds<previous||frame.Seconds>request.Duration+.001||frame.Values.Length!=request.Keys.Length)throw new InvalidDataException("Invalid buffered recording timestamp.");
            for(int i=0;i<frame.Values.Length;i++){var bounds=session.Profile.Bounds[request.Keys[i]];if(!float.IsFinite(frame.Values[i])||frame.Values[i]<bounds[0]-.001||frame.Values[i]>bounds[1]+.001)throw new InvalidDataException("Buffered recording exceeds a modeled control limit.");}previous=frame.Seconds;
        }
    }
}
