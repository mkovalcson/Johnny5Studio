namespace ServoAnimator;

/// <summary>Precomputed environment changes, shared by playback and historical prop sampling.</summary>
internal sealed class SceneTimelineResolver
{
    internal sealed record Snapshot(double Time, BackdropCommand Settings, double PlacementTime, double CameraTime, string Error=null);
    private readonly List<Snapshot> _states=new();
    internal SceneTimelineResolver(BackdropCommand initial,IEnumerable<ServoCommand> commands,string root)
    {
        var current=BackdropCommand.Read(initial.ToJson());
        double placement=double.NegativeInfinity,camera=double.NegativeInfinity;
        _states.Add(new(double.NegativeInfinity,current,placement,camera));
        foreach(var cue in commands.Where(c=>!c.Disable && c.Servo is ServoNames.LoadBackdrop or ServoNames.URDFBackground).OrderBy(c=>c.OffsetSeconds).ThenBy(c=>c.Servo==ServoNames.URDFBackground?1:0))
        {
            try
            {
            var stored=BackdropCommand.Read(cue.TextValue);
            var incoming=string.IsNullOrWhiteSpace(stored.SceneFile)?stored:SavedSceneCommand.Read(root,stored.SceneFile).Settings;
            var apply=stored.Apply??(cue.Servo==ServoNames.URDFBackground?new SceneApplyOptions { Props=stored.Background?.Stage?.Props!=null }:SceneApplyOptions.Full);
            current=SceneSettings.Merge(current,incoming,apply);
            if(apply.Placement) placement=cue.OffsetSeconds;
            if(apply.Camera) camera=cue.OffsetSeconds;
            _states.Add(new(cue.OffsetSeconds,current,placement,camera));
            }
            catch(Exception ex){_states.Add(new(cue.OffsetSeconds,current,placement,camera,ex.Message));}
        }
    }
    internal Snapshot At(double time)
    {
        int lo=0,hi=_states.Count-1;
        while(lo<hi){int mid=(lo+hi+1)/2;if(_states[mid].Time<=time+1e-9)lo=mid;else hi=mid-1;}
        return _states[lo];
    }
}
