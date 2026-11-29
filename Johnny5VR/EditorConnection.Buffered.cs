using Johnny5.VrBridge;
namespace Johnny5VR;
internal sealed partial class EditorConnection
{
    private sealed record BufferedCall(byte[] Packet,TaskCompletionSource<BufferedReply> Reply);
    private readonly System.Collections.Concurrent.ConcurrentQueue<BufferedCall> bufferedCalls=new();
    internal volatile bool BufferedSuspended;
    private string bufferedHeartbeat="";private long nextBufferedHeartbeat;
    internal async Task<BufferedReply> BufferedRequestAsync(BufferedRequest request)
    {
        if(Failure!=null||Process.HasExited)throw new IOException("Editor connection unavailable; buffered take remains in the Player.",Failure);
        var packet=await Task.Run(()=>BufferedWire.Encode(request));
        var reply=new TaskCompletionSource<BufferedReply>(TaskCreationOptions.RunContinuationsAsynchronously);bufferedCalls.Enqueue(new(packet,reply));
        var result=await reply.Task.WaitAsync(TimeSpan.FromMinutes(2),stop.Token);
        if(result.Error!="")throw new InvalidOperationException(result.Error);if(request.Action=="begin"){bufferedHeartbeat=request.Id;nextBufferedHeartbeat=Environment.TickCount64+1000;}return result;
    }
    internal void SuspendBuffered(string id)
    {bufferedHeartbeat="";nextBufferedHeartbeat=Environment.TickCount64+1000;BufferedSuspended=true;Interlocked.Exchange(ref motionPreview,null);Interlocked.Exchange(ref pending,null);}
    internal void ResumeBuffered(){BufferedSuspended=false;bufferedHeartbeat="";}
    private async Task PumpBuffered(BinaryWriter writer,BinaryReader reader)
    {
        async Task<BufferedReply> Exchange(byte[] packet)
        {writer.Write((byte)9);BufferedWire.Write(writer,packet);var bytes=await Task.Run(()=>BufferedWire.Read(reader),stop.Token);return await Task.Run(()=>BufferedWire.Decode<BufferedReply>(bytes),stop.Token);}
        while(bufferedCalls.TryDequeue(out var call))
        {
            try{call.Reply.TrySetResult(await Exchange(call.Packet));}
            catch(Exception ex){call.Reply.TrySetException(ex);throw;}
        }
        if(BufferedSuspended&&bufferedHeartbeat!=""&&Environment.TickCount64>=nextBufferedHeartbeat)
        {nextBufferedHeartbeat=Environment.TickCount64+1000;var reply=await Exchange(BufferedWire.Encode(new BufferedRequest{Action="ping",Id=bufferedHeartbeat}));if(reply.Error!="")throw new IOException(reply.Error);}
    }
}

