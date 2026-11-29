using System.Diagnostics;
using System.Threading.Channels;
using Johnny5.VrBridge;
namespace Johnny5VR;
internal sealed class BufferedNativeTake
{
    internal readonly BufferedSession Session;
    internal readonly BufferedFollowLimiter Limiter;
    internal readonly List<BufferedFrame> Frames=[];
    internal readonly string RecoveryFile;
    internal string[] Keys=[];
    internal readonly HashSet<string> Driven=[];
    internal Func<double>? TestClock;
    internal bool Armed,Finishing;
    internal long OriginTick;
    private double previous;
    private readonly Channel<BufferedFrame> recovery=Channel.CreateUnbounded<BufferedFrame>(new(){SingleReader=true,SingleWriter=true});
    private readonly Task recoveryTask;
    internal Exception? RecoveryError;
    internal double Seconds=>TestClock!=null?Math.Min(Session.Duration,TestClock()):OriginTick==0?0:Math.Min(Session.Duration,Stopwatch.GetElapsedTime(OriginTick).TotalSeconds);
    internal BufferedNativeTake(BufferedSession session,string folder)
    {
        Session=session;Limiter=new(session.Profile);Directory.CreateDirectory(folder);RecoveryFile=Path.Combine(folder,"take-"+session.Id+".j5body");
        recoveryTask=Task.Run(async()=>
        {
            try
            {
                using var file=new FileStream(RecoveryFile,FileMode.CreateNew,FileAccess.Write,FileShare.Read,65536);using var writer=new BinaryWriter(file);
                writer.Write("J5BODY1");BufferedWire.Write(writer,BufferedWire.Encode(session));bool header=false;int count=0;
                await foreach(var frame in recovery.Reader.ReadAllAsync())
                {
                    if(!header){writer.Write(Keys.Length);foreach(string key in Keys)writer.Write(key);header=true;}
                    writer.Write(frame.Seconds);foreach(float value in frame.Values)writer.Write(value);if(++count%90==0)writer.Flush();
                }
            }
            catch(Exception ex){RecoveryError=ex;}
        });
    }
    internal Dictionary<string,float> Capture(VrMotionBatch batch)
    {
        if(!Armed||Finishing)return [];
        double time=Seconds;var values=Limiter.Step(batch,Math.Max(0,time-previous),Session.Tracks);previous=time;foreach(string key in values.Keys)Driven.Add(key);
        if(Keys.Length==0)
        {
            Keys=values.Keys.Order(StringComparer.Ordinal).ToArray();if(Keys.Length==0)return values;
            Add(new(0,Keys.Select(k=>Session.Profile.Values.GetValueOrDefault(k)).ToArray()));
        }
        // Retain every sampled pose, not just the newest scene. Timestamps are
        // QPC-derived elapsed seconds and do not depend on Editor response time.
        Add(new(time,Keys.Select(k=>(float)Math.Round(Limiter.Values.GetValueOrDefault(k))).ToArray()));return values;
    }
    private void Add(BufferedFrame frame)
    {
        if(Frames.Count>=BufferedWire.MaximumFrames)throw new InvalidOperationException("The take reached its sample capacity. Stop and review it.");
        Frames.Add(frame);recovery.Writer.TryWrite(frame);
    }
    internal static (BufferedSession Session,BufferedRequest Request) Recover(string file)
    {
        using var reader=new BinaryReader(File.Open(file,FileMode.Open,FileAccess.Read,FileShare.ReadWrite));
        if(reader.ReadString()!="J5BODY1")throw new InvalidDataException("Not a Player body recording.");
        var session=BufferedWire.Decode<BufferedSession>(BufferedWire.Read(reader));
        int count=reader.ReadInt32();if(count is <1 or >128)throw new InvalidDataException("Invalid recovery channels.");
        string[] keys=Enumerable.Range(0,count).Select(_=>reader.ReadString()).ToArray();var frames=new List<BufferedFrame>();
        long frameBytes=8+4*count;
        // A process interruption can leave an incomplete final frame; keep every
        // complete frame preceding it and validate the complete prefix before import.
        while(reader.BaseStream.Length-reader.BaseStream.Position>=frameBytes)
        {
            if(frames.Count>=BufferedWire.MaximumFrames)throw new InvalidDataException("Recovery take is too large.");
            double at=reader.ReadDouble();float[] values=Enumerable.Range(0,count).Select(_=>reader.ReadSingle()).ToArray();frames.Add(new(at,values));
        }
        var request=new BufferedRequest{Action="complete",Id=session.Id,Keys=keys,Frames=frames.ToArray(),Duration=frames.LastOrDefault()?.Seconds??0};
        BufferedWire.Validate(session,request);return(session,request);
    }
    internal async Task<BufferedRequest> Finish()
    {
        double duration=Seconds;Finishing=true;Armed=false;
        if(Keys.Length>0&&Frames.Count>0&&duration>Frames[^1].Seconds)Add(new(duration,(float[])Frames[^1].Values.Clone()));
        recovery.Writer.TryComplete();await recoveryTask;
        return new(){Action="complete",Id=Session.Id,Keys=Keys,Frames=Frames.ToArray(),Duration=duration,OriginTick=OriginTick};
    }
}
