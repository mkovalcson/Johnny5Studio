namespace ServoAnimator;

public partial class WaveformView
{
    private const float AudioLaneHeight = 22f;
    private const float VideoLaneHeight = 24f;

    private List<AudioClipVisual> _audioClips = new();
    public List<AudioClipVisual> AudioClips
    {
        get => _audioClips;
        set
        {
            bool hadAudio = HasAudioLane;
            _audioClips = value;
            if (hadAudio != HasAudioLane) OnMediaLanesChanged();
        }
    }

    private string _primaryAudioName = "";
    public string PrimaryAudioName
    {
        get => _primaryAudioName;
        set
        {
            bool hadAudio = HasAudioLane;
            _primaryAudioName = value;
            if (hadAudio != HasAudioLane) OnMediaLanesChanged();
        }
    }

    private List<VideoClipVisual> _videoClips = new();
    public List<VideoClipVisual> VideoClips
    {
        get => _videoClips;
        set
        {
            bool hadVideo = HasVideoLane;
            _videoClips = value;
            if (hadVideo != HasVideoLane) OnMediaLanesChanged();
        }
    }

    internal event Action MediaLanesChanged;

    private void OnMediaLanesChanged()
    {
        InvalidateVisual();
        MediaLanesChanged?.Invoke();
    }

    private bool HasPrimaryAudio => !string.IsNullOrEmpty(PrimaryAudioName);
    private bool HasAudioLane => ShowsAudio && (HasPrimaryAudio || AudioClips.Count > 0);
    private bool HasVideoLane => ShowsVideo && VideoClips.Count > 0;

    internal float MediaLaneHeight(int lane)
    {
        float audio = (lane is -1 or 0) && HasAudioLane ? AudioLaneHeight : 0;
        float video = (lane is -1 or 2) && HasVideoLane ? VideoLaneHeight : 0;
        return audio + video;
    }

    private float VideoLaneTop => (float)ActualHeight - AxisHeight - MediaLaneHeight(2);
    private float AudioLaneBottom => ThreeLanes ? (float)ActualHeight / 3 - AxisHeight : VideoLaneTop;
    private float WaveBottom => AudioLaneBottom - MediaLaneHeight(0);

    internal float CommandStemEnd(int category)
    {
        float height = (float)ActualHeight;
        float mediaHeight = MediaLaneHeight(ThreeLanes ? category : -1);
        float plotBottom = (ThreeLanes ? (category + 1) * height / 3 : height) - AxisHeight - mediaHeight;
        if (!CombinedPresentation) return plotBottom;

        float inset = ThreeLanes ? 0 : SplineView.CombinedTopInset;
        float splineHeight = ThreeLanes ? height : Math.Max(0, height - inset - AxisHeight);
        var (top, graphHeight) = SplineView.CombinedGraphBounds(splineHeight, ThreeLanes, category, mediaHeight);
        return Math.Min(plotBottom, inset + top + SplineView.StandardValueY(-100, graphHeight));
    }

    internal bool IsInMediaLane(double y)
        => (HasAudioLane && y >= WaveBottom && y < AudioLaneBottom)
            || (HasVideoLane && y >= VideoLaneTop && y < VideoLaneTop + VideoLaneHeight);
}
