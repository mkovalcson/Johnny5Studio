using System.Diagnostics;

namespace ServoAnimator;

public sealed partial class RobotHeadView
{
    private static readonly TimeSpan Dx11SettleTime = TimeSpan.FromMilliseconds(200);
    private static readonly TimeSpan Dx11FrameTimeout = TimeSpan.FromSeconds(1);
    private long? _dx11InteractionStarted;
    private int _dx11SettlingFrames;

    // D3DImage presentation needs multiple completed draws after a changed scene,
    // even when playback and continuous idle rendering are both off.
    internal void RequestSettledPreviewFrame()
    {
        KeepDx11AwakeForInteraction();
        UrdfRenderLoop.Current.RequestFrame();
    }

    private void KeepDx11AwakeForInteraction()
    {
        if (_dx11 == null || !IsLoaded || !IsVisible) return;
        _dx11InteractionStarted = Stopwatch.GetTimestamp();
        _dx11SettlingFrames = 0;
        UpdateContinuousRendering();
        UrdfRenderLoop.Current.RequestFrame();
    }

    private void EndCameraOrbit()
    {
        if (!_orbiting) return;
        _orbiting = false;
        KeepDx11AwakeForInteraction();
    }

    private void FinishDx11InteractionFrame(bool drewFrame)
    {
        if (_dx11InteractionStarted is not long started) return;
        if (drewFrame) _dx11SettlingFrames = Math.Min(6, _dx11SettlingFrames + 1);
        if (!CanIdleAfterDx11Interaction(Stopwatch.GetElapsedTime(started), _orbiting, drewFrame, _dx11SettlingFrames))
            return;

        _dx11InteractionStarted = null;
        UpdateContinuousRendering();
    }

    // Wait for a draw after the settle period. A surface that cannot draw must
    // still release the render loop instead of keeping the GPU awake indefinitely.
    internal static bool CanIdleAfterDx11Interaction(TimeSpan elapsed, bool dragging, bool drewFrame, int completedFrames = 6) =>
        !dragging && (elapsed >= Dx11FrameTimeout || (drewFrame && completedFrames >= 6 && elapsed >= Dx11SettleTime));
}
