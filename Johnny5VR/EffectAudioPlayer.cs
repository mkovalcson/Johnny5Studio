using NAudio.Wave;
namespace Johnny5VR;

internal sealed record ScheduledEffectSound(double Time,string Reference,double Volume,bool Required);
internal sealed class EffectAudioPlayer:IDisposable
{
    private readonly List<(AudioFileReader Reader,WaveOutEvent Output)> sounds=[];
    private readonly Action<string,double>? playbackOverride;
    private EffectCue[]? previous;
    private long previousEpoch=long.MinValue;
    private double last;
    private bool hasRun;
    internal EffectAudioPlayer(Action<string,double>? playbackOverride=null)=>this.playbackOverride=playbackOverride;

    internal void Step(EffectCue[] cues,double time,bool running,bool visible,string config,long epoch=0,double startPosition=0)
    {
        if(!double.IsFinite(time)||!double.IsFinite(startPosition))throw new ArgumentException("Audio timeline positions must be finite.");
        if(!ReferenceEquals(previous,cues)||previousEpoch!=epoch)
        {
            ClearSounds();previous=cues;previousEpoch=epoch;
            // A fresh sequence/loop/preview begins at its transport origin even
            // if its first rendered frame arrives late. Negative carried cues
            // are historical state and must not produce sound again.
            last=startPosition-1e-9;hasRun=false;
        }
        else if(time<last)
        {
            // A backward scrub rebases the cursor without replaying past sounds.
            ClearSounds();last=time;
        }
        foreach(var p in sounds.Where(s=>s.Output.PlaybackState==PlaybackState.Stopped).ToArray())
        {p.Output.Dispose();p.Reader.Dispose();sounds.Remove(p);}
        if(!running){ClearSounds();last=!hasRun&&Math.Abs(time-startPosition)<=1e-9?startPosition-1e-9:time;return;}

        // Keep the last observed paused position on resume. Replacing it with
        // 'time - 100ms' loses cues during a slow first resumed frame.
        foreach(var sound in Between(cues,last,time,visible))
        {
            string path=LibraryJson.Resolve(config,sound.Reference);
            if(!File.Exists(path))
            {if(sound.Required)throw new FileNotFoundException("Effect sound is missing",path);continue;}
            Play(path,sound.Volume);
        }
        last=time;hasRun=true;
    }

    internal static IEnumerable<ScheduledEffectSound> Between(EffectCue[] cues,double after,double through,bool visible)
    {
        var due=new List<ScheduledEffectSound>();
        foreach(var cue in cues)
        {
            if(cue.Servo=="UrdfBeam"&&cue.Time>after&&cue.Time<=through)
            {
                var beam=BeamSettings.Read(cue.Text);if(beam.Sound=="none")continue;
                string file=beam.Sound=="default"?"Library/Audio/Beam_"+(beam.In?"In":"Out")+".wav":beam.Sound;
                due.Add(new(cue.Time,file,beam.Volume,true));
            }
            else if(visible&&cue.Servo=="FireLaser"&&cue.Time<=through)
            {
                var laser=LaserSettings.Read(cue.Text);if(laser.Sound=="none")continue;
                string file=laser.Sound switch{"default"=>"Library/Audio/Laser_Fire.wav","medium"=>"Library/Audio/Laser_Medium.wav","heavy"=>"Library/Audio/Laser_Heavy.wav",_=>laser.Sound};
                for(int i=0;i<laser.Shots;i++)
                {
                    double start=cue.Time+i*laser.Interval;
                    if(start>after&&start<=through)due.Add(new(start,file,laser.Volume,false));
                }
            }
        }
        return due.OrderBy(s=>s.Time);
    }
    private void Play(string path,double volume)
    {
        if(playbackOverride!=null){playbackOverride(path,volume);return;}
        if(sounds.Count>=8){var first=sounds[0];first.Output.Stop();first.Output.Dispose();first.Reader.Dispose();sounds.RemoveAt(0);}
        AudioFileReader? reader=null;WaveOutEvent? output=null;
        try{reader=new(path){Volume=(float)(volume/100)};output=new(){DesiredLatency=60};output.Init(reader);output.Play();sounds.Add((reader,output));}
        catch{output?.Dispose();reader?.Dispose();throw;}
    }
    private void ClearSounds(){foreach(var p in sounds){p.Output.Stop();p.Output.Dispose();p.Reader.Dispose();}sounds.Clear();}
    public void Dispose(){ClearSounds();previous=null;previousEpoch=long.MinValue;}
}


