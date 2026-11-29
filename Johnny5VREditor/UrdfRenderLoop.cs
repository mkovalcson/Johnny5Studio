using System.Windows.Media;

namespace ServoAnimator;

/// <summary>One ordered visual heartbeat: timeline, targets, motion, background,
/// scene synchronization, then explicit DX11 drawing (WPF draws after the callback).
/// Visual work is capped near 60 Hz; timeline/audio dispatch retains display cadence.
/// A late frame never queues a burst of obsolete updates.</summary>
internal sealed class UrdfRenderLoop
{
    [ThreadStatic] private static UrdfRenderLoop _current;
    internal static UrdfRenderLoop Current => _current ??= new();
    // RenderingTime can be quantized to milliseconds. A small allowance prevents
    // a nominal 60 Hz frame from being skipped for arriving a fraction early.
    private readonly PlaybackFrameCadence _cadence = new(60, earlyToleranceSeconds: .001);
    private readonly bool _attachToRendering;
    private readonly HashSet<RobotHeadView> _continuousViews = new();
    private Action<TimeSpan> _animation, _preview, _targets, _motion, _background, _synchronize, _render;
    private TimeSpan _lastFrame = TimeSpan.MinValue;
    private bool _subscribed, _frameRequested;
    internal Dictionary<string,double> CallbackMilliseconds { get; }=new();
    internal double AnimationMilliseconds { get; private set; }
    internal double UpdateMilliseconds { get; private set; }
    internal double SynchronizeMilliseconds { get; private set; }
    internal double RenderMilliseconds { get; private set; }
    internal bool IsAdvancing { get; private set; }
    internal bool IsActive { get; private set; }
    internal event Action Idle;

    internal UrdfRenderLoop(bool attachToRendering = true) => _attachToRendering = attachToRendering;
    internal int ParticipantCount => Count(_animation) + Count(_preview) + Count(_targets) + Count(_motion) + Count(_background) + Count(_synchronize) + Count(_render);
    private static int Count(Action<TimeSpan> callbacks) => callbacks?.GetInvocationList().Length ?? 0;

    internal void AddAnimation(Action<TimeSpan> callback) { _animation -= callback; _animation += callback; UpdateSubscription(); }
    internal void RemoveAnimation(Action<TimeSpan> callback) { _animation -= callback; RequestFrame(); }
    // The controller polls separately and wakes the visual preview only for queued work.
    internal void AddPreview(Action<TimeSpan> callback) { _preview -= callback; _preview += callback; RequestFrame(); }
    internal void RemovePreview(Action<TimeSpan> callback) { _preview -= callback; UpdateSubscription(); }
    internal void AddTargets(Action<TimeSpan> callback) { _targets -= callback; _targets += callback; UpdateSubscription(); }
    internal void RemoveTargets(Action<TimeSpan> callback) { _targets -= callback; RequestFrame(); }
    internal void AddMotion(Action<TimeSpan> callback) { _motion -= callback; _motion += callback; RequestFrame(); }
    internal void RemoveMotion(Action<TimeSpan> callback) { _motion -= callback; UpdateSubscription(); }
    internal void AddBackground(Action<TimeSpan> callback) { _background -= callback; _background += callback; RequestFrame(); }
    internal void RemoveBackground(Action<TimeSpan> callback) { _background -= callback; UpdateSubscription(); }
    internal void AddSynchronize(Action<TimeSpan> callback) { _synchronize -= callback; _synchronize += callback; RequestFrame(); }
    internal void RemoveSynchronize(Action<TimeSpan> callback) { _synchronize -= callback; UpdateSubscription(); }
    internal void AddRender(Action<TimeSpan> callback) { _render -= callback; _render += callback; RequestFrame(); }
    internal void RemoveRender(Action<TimeSpan> callback) { _render -= callback; UpdateSubscription(); }

    internal void SetContinuousRendering(RobotHeadView view, bool enabled)
    {
        bool changed = enabled ? _continuousViews.Add(view) : _continuousViews.Remove(view);
        if (changed) UpdateSubscription();
    }

    internal void RequestFrame()
    {
        _frameRequested = true;
        UpdateSubscription();
    }

    private void UpdateSubscription()
    {
        if (_frameRequested && ParticipantCount == 0) _frameRequested = false;
        bool needed = _frameRequested || _animation != null || _targets != null || _continuousViews.Count != 0;
        if (_attachToRendering && needed != _subscribed)
        {
            if (needed) CompositionTarget.Rendering += Rendering;
            else CompositionTarget.Rendering -= Rendering;
            _subscribed = needed;
        }
        if (IsActive == needed) return;
        IsActive = needed;
        if (!needed)
        {
            _cadence.Reset();
            _lastFrame = TimeSpan.MinValue;
            Idle?.Invoke();
        }
    }

    private void Rendering(object sender, EventArgs e)
    {
        if (IsActive && e is RenderingEventArgs frame) Advance(frame.RenderingTime);
    }

    private void InvokeMeasured(Action<TimeSpan> callbacks,TimeSpan frameTime)
    {
        if(callbacks==null)return;
        foreach(Action<TimeSpan> callback in callbacks.GetInvocationList())
        {
            long started=System.Diagnostics.Stopwatch.GetTimestamp();callback(frameTime);
            CallbackMilliseconds[callback.Method.DeclaringType.Name+"."+callback.Method.Name]=System.Diagnostics.Stopwatch.GetElapsedTime(started).TotalMilliseconds;
        }
    }
    internal bool Advance(TimeSpan frameTime)
    {
        if (IsAdvancing || _lastFrame == frameTime) return false;
        if (frameTime < _lastFrame) _cadence.Reset();
        _lastFrame = frameTime;
        IsAdvancing = true;
        try
        {
            long stamp=System.Diagnostics.Stopwatch.GetTimestamp();
            _animation?.Invoke(frameTime);
            AnimationMilliseconds=System.Diagnostics.Stopwatch.GetElapsedTime(stamp).TotalMilliseconds;
            if (!_cadence.IsDue(frameTime)) return false;
            _frameRequested = false;
            stamp=System.Diagnostics.Stopwatch.GetTimestamp();
            InvokeMeasured(_preview,frameTime);
            InvokeMeasured(_targets,frameTime);
            InvokeMeasured(_motion,frameTime);
            InvokeMeasured(_background,frameTime);
            UpdateMilliseconds=System.Diagnostics.Stopwatch.GetElapsedTime(stamp).TotalMilliseconds;
            stamp=System.Diagnostics.Stopwatch.GetTimestamp();
            _synchronize?.Invoke(frameTime);
            SynchronizeMilliseconds=System.Diagnostics.Stopwatch.GetElapsedTime(stamp).TotalMilliseconds;
            stamp=System.Diagnostics.Stopwatch.GetTimestamp();
            _render?.Invoke(frameTime);
            RenderMilliseconds=System.Diagnostics.Stopwatch.GetElapsedTime(stamp).TotalMilliseconds;
            return true;
        }
        finally
        {
            IsAdvancing = false;
            UpdateSubscription();
        }
    }
}
