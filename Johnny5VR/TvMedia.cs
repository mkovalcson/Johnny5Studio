using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using NAudio.MediaFoundation;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;

namespace Johnny5VR;

/// <summary>One TV picture: tightly packed, top-down BGRA rows. <see cref="Version"/> changes with every new picture.</summary>
internal sealed record TvPicture(int Width,int Height,byte[] Pixels,long Version);

internal static class TvImage
{
    private static long version;
    internal static long NextVersion()=>Interlocked.Increment(ref version);
    internal const int MaxSize=2048;
    internal static TvPicture Load(string path)
    {
        using var source=new Bitmap(path);
        double scale=Math.Min(1,Math.Min((double)MaxSize/source.Width,(double)MaxSize/source.Height));
        int width=Math.Max(1,(int)(source.Width*scale)),height=Math.Max(1,(int)(source.Height*scale));
        using var sized=new Bitmap(width,height,PixelFormat.Format32bppArgb);
        using(var g=Graphics.FromImage(sized)){g.InterpolationMode=System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;g.DrawImage(source,0,0,width,height);}
        var bits=sized.LockBits(new Rectangle(0,0,width,height),ImageLockMode.ReadOnly,PixelFormat.Format32bppArgb);
        try
        {
            var pixels=new byte[width*height*4];
            for(int y=0;y<height;y++)Marshal.Copy(bits.Scan0+y*bits.Stride,pixels,y*width*4,width*4);
            return new(width,height,pixels,NextVersion());
        }
        finally{sized.UnlockBits(bits);}
    }
}

/// <summary>Plays a TV Show video on the VR TV: a background Media Foundation reader decodes the picture for the
/// position the timeline asks for (the same RGB32 source-reader path as the editor's VideoFrames), and NAudio
/// plays its sound, re-synchronised when it drifts.</summary>
internal sealed class TvVideoPlayer:IDisposable
{
    private static readonly Guid VideoMajorType=new("73646976-0000-0010-8000-00AA00389B71");
    private static readonly Guid Rgb32=new("00000016-0000-0010-8000-00AA00389B71");
    private static readonly Guid FrameSize=new("1652c33d-d6b2-4012-b834-72030849a37d");
    private static readonly Guid DefaultStride=new("644b4e48-1e02-4516-b0eb-c01ca9d49ac6");
    private static readonly Guid EnableVideoProcessing=new("fb394f3d-ccf1-42ee-bbb3-f9b845d5681d");
    private static readonly Guid PresentationDuration=new("6c990d33-bb8e-477a-8598-0d5d96fcd88a");   // MF_PD_DURATION
    private const int FirstVideoStream=unchecked((int)0xFFFFFFFC),AllStreams=unchecked((int)0xFFFFFFFE),MediaSource=unchecked((int)0xFFFFFFFF);
    private const double ReadAheadSeconds=1.5;
    // Pictures are decoded at most this large; the TV is well under a metre across.
    private const int MaxWidth=1280;

    private readonly object gate=new();
    private string? path;
    private Thread? worker;
    private CancellationTokenSource? cancel;
    private double wanted;
    private TvPicture? latest;
    private long delivered;
    private string error="";
    private MediaFoundationReader? audioReader;
    private SampleChannel? audioChannel;
    private WaveOutEvent? audioOutput;
    private bool audioPlaying;
    private long nextResync;
    internal double? Duration {get;private set;}
    internal string Error{get{lock(gate)return error;}}

    /// <summary>Show <paramref name="show"/> at media time <paramref name="seconds"/>.</summary>
    internal void Sync(string file,TvShowSettings show,double seconds,bool running,bool audible)
    {
        if(!string.Equals(file,path,StringComparison.OrdinalIgnoreCase))Open(file);
        var (position,ended)=TvPlayback.VideoPosition(show,seconds,Duration);
        lock(gate)wanted=position;
        SyncAudio(position,running&&!ended&&audible,show.Volume);
    }
    /// <summary>The newest decoded picture not yet handed out, if any.</summary>
    internal TvPicture? TakePicture()
    {
        lock(gate){if(latest==null||latest.Version==delivered)return null;delivered=latest.Version;return latest;}
    }
    internal void Stop()
    {
        cancel?.Cancel();worker?.Join(2000);cancel?.Dispose();cancel=null;worker=null;path=null;Duration=null;
        lock(gate){latest=null;delivered=0;error="";}
        audioOutput?.Stop();audioOutput?.Dispose();audioReader?.Dispose();audioOutput=null;audioReader=null;audioChannel=null;audioPlaying=false;
    }
    public void Dispose()=>Stop();

    private void Open(string file)
    {
        Stop();path=file;
        try
        {
            audioReader=new MediaFoundationReader(file);audioChannel=new SampleChannel(audioReader,true);
            audioOutput=new WaveOutEvent{DesiredLatency=80};audioOutput.Init(audioChannel);
            Duration=audioReader.TotalTime.TotalSeconds>0?audioReader.TotalTime.TotalSeconds:null;
        }
        catch(Exception ex) when(ex is COMException or InvalidOperationException or ArgumentException)
        {
            // A silent video has no audio stream; its picture still plays.
            audioOutput?.Dispose();audioReader?.Dispose();audioOutput=null;audioReader=null;audioChannel=null;
        }
        cancel=new();var token=cancel.Token;
        worker=new Thread(()=>Decode(file,token)){IsBackground=true,Name="TV video decoder"};worker.Start();
    }

    private void SyncAudio(double position,bool play,double volume)
    {
        if(audioOutput==null||audioReader==null||audioChannel==null)return;
        audioChannel.Volume=(float)Math.Clamp(volume/100,0,1);
        if(!play||volume<=0)
        {
            if(audioPlaying){audioOutput.Pause();audioPlaying=false;}
            return;
        }
        long now=Environment.TickCount64;
        double heard=audioReader.CurrentTime.TotalSeconds-audioOutput.DesiredLatency/1000.0;
        if(!audioPlaying)
        {
            if(Math.Abs(heard-position)>.04)audioReader.CurrentTime=TimeSpan.FromSeconds(position);
            audioOutput.Play();audioPlaying=true;nextResync=now+500;
        }
        else if(now>=nextResync&&Math.Abs(heard-position)>.3)
        {
            audioReader.CurrentTime=TimeSpan.FromSeconds(position);nextResync=now+500;
        }
    }

    private void Decode(string file,CancellationToken token)
    {
        IMFSourceReader? reader=null;int width=0,height=0,stride=0;
        try
        {
            MediaFoundationApi.Startup();
            void OpenReader()
            {
                if(reader!=null)Marshal.ReleaseComObject(reader);
                var attributes=MediaFoundationApi.CreateAttributes(1);attributes.SetUINT32(EnableVideoProcessing,1);
                MediaFoundationInterop.MFCreateSourceReaderFromURL(file,attributes,out reader);
                reader.SetStreamSelection(AllStreams,false);reader.SetStreamSelection(FirstVideoStream,true);
                var type=MediaFoundationApi.CreateMediaType();
                type.SetGUID(MediaFoundationAttributes.MF_MT_MAJOR_TYPE,VideoMajorType);type.SetGUID(MediaFoundationAttributes.MF_MT_SUBTYPE,Rgb32);
                try{reader.SetCurrentMediaType(FirstVideoStream,IntPtr.Zero,type);}
                catch(COMException){throw new InvalidOperationException("This file has no video picture Windows can decode.");}
                reader.GetCurrentMediaType(FirstVideoStream,out IMFMediaType actual);
                actual.GetUINT64(FrameSize,out long size);width=(int)(size>>32);height=(int)(size&0xFFFFFFFF);stride=width*4;
                try{actual.GetUINT32(DefaultStride,out int reported);if(reported!=0)stride=reported;}catch(COMException){}
                Marshal.ReleaseComObject(actual);
                if(Duration==null&&ReadDuration(reader) is {} d)Duration=d;
            }
            OpenReader();
            bool seekable=true;double position=0,frameStart=0,frameEnd=0;bool have=false,ended=false;
            while(!token.IsCancellationRequested)
            {
                double target;lock(gate)target=wanted;
                if(Duration is >0)target=Math.Clamp(target,0,Math.Max(0,Duration.Value-.001));
                if(have&&target>=frameStart-1e-6&&(target<frameEnd||ended)){Thread.Sleep(4);continue;}
                if(target<position-1e-6||target>frameEnd+ReadAheadSeconds)
                {
                    have=false;ended=false;frameEnd=0;
                    if(seekable)try{Seek(reader!,target);position=target;}catch(COMException){seekable=false;}
                    if(!seekable&&target<position-1e-6){OpenReader();position=0;}
                }
                byte[]? picture=null;
                while(!token.IsCancellationRequested)
                {
                    reader!.ReadSample(FirstVideoStream,0,out _,out var flags,out ulong timestamp,out IMFSample sample);
                    if(((int)flags&2)!=0){ended=true;if(sample!=null)Marshal.ReleaseComObject(sample);break;}   // end of stream
                    if(sample==null)continue;
                    try
                    {
                        sample.GetSampleDuration(out long length);
                        frameStart=(long)timestamp/1e7;frameEnd=((long)timestamp+Math.Max(length,1))/1e7;position=frameStart;
                        if(frameEnd>target||picture==null)picture=Copy(sample,width,height,stride);
                    }
                    finally{Marshal.ReleaseComObject(sample);}
                    if(frameEnd>target)break;
                }
                if(picture!=null)
                {
                    have=true;var shown=Scale(picture,width,height);
                    lock(gate)latest=shown;
                }
                else if(ended&&!have){lock(gate)error="No picture could be decoded from this video.";Thread.Sleep(50);}
            }
        }
        catch(Exception ex) when(ex is COMException or InvalidOperationException or InvalidDataException or IOException)
        {lock(gate)error=ex.Message;Diagnostics.Log(ex);}
        finally{if(reader!=null)Marshal.ReleaseComObject(reader);}
    }

    private static double? ReadDuration(IMFSourceReader reader)
    {
        IntPtr variant=Marshal.AllocHGlobal(24);
        try
        {
            for(int i=0;i<24;i+=8)Marshal.WriteInt64(variant,i,0);
            reader.GetPresentationAttribute(MediaSource,PresentationDuration,variant);
            long units=Marshal.ReadInt64(variant,8);return units>0?units/1e7:null;
        }
        catch(COMException){return null;}
        finally{Marshal.FreeHGlobal(variant);}
    }

    private static void Seek(IMFSourceReader reader,double seconds)
    {
        IntPtr variant=Marshal.AllocHGlobal(24);
        try
        {
            for(int i=0;i<24;i+=8)Marshal.WriteInt64(variant,i,0);
            Marshal.WriteInt16(variant,0,20);Marshal.WriteInt64(variant,8,(long)(Math.Max(0,seconds)*1e7));   // VT_I8, 100 ns units
            reader.SetCurrentPosition(Guid.Empty,variant);
        }
        finally{Marshal.FreeHGlobal(variant);}
    }

    [ComImport,Guid("7DC9D5F9-9ED9-44EC-9BBF-0600BB589FBB"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface VideoBuffer2D{void Lock2D(out IntPtr firstScanline,out int pitch);void Unlock2D();}

    /// <summary>RGB32 to top-down, tightly packed BGRA rows (the editor's VideoFrames.Copy).</summary>
    private static byte[] Copy(IMFSample sample,int width,int height,int stride)
    {
        sample.GetBufferCount(out int count);
        IMFMediaBuffer buffer;
        if(count==1)sample.GetBufferByIndex(0,out buffer);else sample.ConvertToContiguousBuffer(out buffer);
        int rowBytes=checked(width*4);var pixels=new byte[checked(rowBytes*height)];
        try
        {
            if(buffer is VideoBuffer2D surface)
            {
                surface.Lock2D(out var top,out int pitch);
                try{CopyRows(top,pitch);}finally{surface.Unlock2D();}
            }
            else
            {
                buffer.Lock(out var data,out _,out int length);
                try
                {
                    int pitch=ServoAnimator.VideoFrameLayout.LinearPitch(rowBytes,height,stride,length);
                    CopyRows(stride<0?data+(height-1)*pitch:data,stride<0?-pitch:pitch);
                }
                finally{buffer.Unlock();}
            }
            for(int i=3;i<pixels.Length;i+=4)pixels[i]=255;
            return pixels;
        }
        finally{Marshal.ReleaseComObject(buffer);}
        void CopyRows(IntPtr top,int pitch)
        {
            if(Math.Abs((long)pitch)<rowBytes)throw new InvalidDataException("Invalid RGB32 video row pitch.");
            for(int y=0;y<height;y++)Marshal.Copy(top+checked(y*pitch),pixels,y*rowBytes,rowBytes);
        }
    }

    /// <summary>Box-filter large pictures down to <see cref="MaxWidth"/> so uploads stay small.</summary>
    private static TvPicture Scale(byte[] pixels,int width,int height)
    {
        int factor=1;while(width/factor>MaxWidth)factor++;
        if(factor==1)return new(width,height,pixels,TvImage.NextVersion());
        int w=width/factor,h=height/factor;var output=new byte[w*h*4];int area=factor*factor;
        for(int y=0;y<h;y++)for(int x=0;x<w;x++)
        {
            int b=0,g=0,r=0;
            for(int dy=0;dy<factor;dy++){int row=((y*factor+dy)*width+x*factor)*4;for(int dx=0;dx<factor;dx++){int i=row+dx*4;b+=pixels[i];g+=pixels[i+1];r+=pixels[i+2];}}
            int o=(y*w+x)*4;output[o]=(byte)(b/area);output[o+1]=(byte)(g/area);output[o+2]=(byte)(r/area);output[o+3]=255;
        }
        return new(w,h,output,TvImage.NextVersion());
    }
}
