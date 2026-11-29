using Johnny5.VrBridge;
using ServoAnimator;
namespace Johnny5VR;
internal static class BufferedRecordingChecks
{
    internal static void Run(string output)
    {
        var checks=new List<string>();
        void Check(bool ok,string message){if(!ok)throw new InvalidOperationException(message);checks.Add("PASS: "+message);}
        void Reject(Action action,string message){bool rejected=false;try{action();}catch(InvalidDataException){rejected=true;}Check(rejected,message);}
        string folder=Path.Combine(Path.GetDirectoryName(Path.GetFullPath(output))!,"buffered-take-check-"+Guid.NewGuid());
        var profile=new BufferedFollowProfile();
        profile.Values["URDFStageX"]=0;profile.Bounds["URDFStageX"]=[-10000,10000];
        profile.Values["NeckTurn"]=20;profile.Bounds["NeckTurn"]=[-100,100];
        profile.Pulses["NeckTurn"]=new(2000,1500,1000,200,400);
        var session=new BufferedSession{Id=Guid.NewGuid().ToString(),Tracks=VrRecordingTracks.Travel,Duration=600,Profile=profile};
        double clock=0;var take=new BufferedNativeTake(session,folder){TestClock=()=>clock,Armed=true,OriginTick=1};
        for(int i=1;i<=900;i++){clock=i/90d;take.Capture(new("test","test",1/90f,60,new(){{"URDFStageX",1000},{"NeckTurn",100}}));}
        clock=10.01;var request=take.Finish().GetAwaiter().GetResult();
        Check(request.Frames.Length==902,"900 tracking frames survive without any Editor scene requests, plus initial and final holds.");
        Check(request.Frames[1].Seconds==1/90d&&request.Frames[900].Seconds==10,"Recording retains tracking timestamps independently of Editor refresh.");
        Check(request.Keys.SequenceEqual(new[]{"URDFStageX"})&&!take.Driven.Contains("NeckTurn"),"Unarmed neck playback is not replaced by local tracking.");
        Check(Math.Abs(take.Limiter.Values["URDFStageX"]-1000)<.1&&take.Limiter.Values["NeckTurn"]==20,"Local follow reaches its target and preserves unarmed pose values.");
        BufferedWire.Validate(session,request);var roundtrip=BufferedWire.Decode<BufferedRequest>(BufferedWire.Encode(request));
        Check(roundtrip.Frames.Length==request.Frames.Length&&roundtrip.Frames[451].Values.SequenceEqual(request.Frames[451].Values),"Compressed bulk transfer preserves every sample.");
        using(var reader=new BinaryReader(File.OpenRead(take.RecoveryFile)))
        {
            Check(reader.ReadString()=="J5BODY1"&&BufferedWire.Decode<BufferedSession>(BufferedWire.Read(reader)).Id==session.Id,"Recovery file stores the take context and calibration.");
            int keys=reader.ReadInt32();for(int i=0;i<keys;i++)reader.ReadString();int frames=0;double last=0;
            while(reader.BaseStream.Position<reader.BaseStream.Length){last=reader.ReadDouble();for(int i=0;i<keys;i++)reader.ReadSingle();frames++;}
            Check(frames==902&&last==clock&&take.RecoveryError==null,"Asynchronous recovery writer flushes every retained frame on stop.");
        }
        var recovered=BufferedNativeTake.Recover(take.RecoveryFile);
        Check(recovered.Request.Frames.Length==902&&recovered.Session.Id==session.Id,"Recovery reloads a complete take for retry after restart.");
        using(var tail=new FileStream(take.RecoveryFile,FileMode.Append)){tail.WriteByte(42);}
        Check(BufferedNativeTake.Recover(take.RecoveryFile).Request.Frames.Length==902,"Recovery retains every complete sample before an interrupted final write.");
        var bad=BufferedWire.Decode<BufferedRequest>(BufferedWire.Encode(request));bad.Keys=["NeckTurn"];Reject(()=>BufferedWire.Validate(session,bad),"Import rejects an unarmed control.");
        bad=BufferedWire.Decode<BufferedRequest>(BufferedWire.Encode(request));bad.Frames[2]=new(-1,[0]);Reject(()=>BufferedWire.Validate(session,bad),"Import rejects invalid timestamps.");
        bad=BufferedWire.Decode<BufferedRequest>(BufferedWire.Encode(request));bad.Frames[2]=new(.02,[float.NaN]);Reject(()=>BufferedWire.Validate(session,bad),"Import rejects nonfinite samples.");
        bad=BufferedWire.Decode<BufferedRequest>(BufferedWire.Encode(request));bad.Frames[2]=new(.02,[20000]);Reject(()=>BufferedWire.Validate(session,bad),"Import rejects samples beyond the modeled bounds.");
        var limiter=new BufferedFollowLimiter(profile);limiter.Step(new("","",1,60,new(){{"URDFStageX",1000}}),1,VrRecordingTracks.Travel);
        Check(Math.Abs(limiter.Values["URDFStageX"]-5)<.001,"A late tracking frame respects the 50ms movement limit.");
        Check(Math.Abs(profile.Pulses["NeckTurn"].Advance(20,1,.05)-24)<.001&&Math.Abs(profile.Pulses["NeckTurn"].Advance(20,-1,.05)-18)<.001,"Reversed neck calibration uses the correct directional PWM speed.");
        var definition=BodyControlCatalog.Find(ServoNames.B_ElbowLeft);string key=definition.Servo.ToString();
        profile.Bodies[key]=BodyMotionSetting.Default(definition);profile.Values[key]=0;profile.Bounds[key]=[-100,100];profile.Velocities[key]=.5;
        limiter=new(profile);double before=profile.Bodies[key].Map(0,definition);
        limiter.Step(new("","",.02f,360,new(){{key,(float)(before+1)}}),.02,VrRecordingTracks.LeftArm);
        Check(Math.Abs(profile.Bodies[key].Map(limiter.Values[key],definition)-before-.03)<.0001,"Body movement obeys the exported URDF joint velocity.");
        var full=new BufferedNativeTake(new(){Id=Guid.NewGuid().ToString(),Tracks=session.Tracks,Duration=600,Profile=profile},folder){TestClock=()=>clock,Armed=true};
        for(int i=1;i<=54000;i++){clock=i/90d;full.Capture(new("","",1/90f,60,new(){{"URDFStageX",0}}));}
        var complete=full.Finish().GetAwaiter().GetResult();BufferedWire.Validate(full.Session,complete);
        Check(complete.Frames.Length==54001&&complete.Duration==600&&complete.Frames[^1].Seconds==600,"A full ten-minute 90Hz take retains all 54,000 tracking samples.");
        File.WriteAllLines(output,checks);Console.WriteLine(string.Join(Environment.NewLine,checks));
    }
}
