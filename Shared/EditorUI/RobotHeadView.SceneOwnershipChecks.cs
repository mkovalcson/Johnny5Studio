namespace ServoAnimator;
public sealed partial class RobotHeadView
{
    internal void CheckRendererSceneOwnership(Action<bool,string> check)
    {
        try
        {
            check(SelectRenderer(UrdfRenderer.Direct3D11),"The Direct3D renderer is available for scene ownership checks.");
            check(_viewport.Children.Count==0 && _wpfSceneVisual?.Content==_sceneLightingRoot,"Direct3D playback disconnects the hidden WPF scene while retaining its model for picking and capture.");
            using(UseWpfForBitmapCapture())
                check(_viewport.Children.Contains(_wpfSceneVisual),"Bitmap capture temporarily restores the complete WPF scene.");
            check(_viewport.Children.Count==0,"Completing a bitmap capture releases the duplicate WPF composition resources again.");
            FallbackRenderer(new TimeoutException("test shared-surface timeout"));
            check(ActiveRenderer==UrdfRenderer.Wpf && RendererError.Contains("timeout"),"A presentation failure restores the WPF renderer rather than leaving a blank Direct3D viewport.");
            check(_viewport.Children.Contains(_wpfSceneVisual),"Switching back to WPF restores the original scene without reloading the robot.");
        }
        finally{SelectRenderer(UrdfRenderer.Wpf);}
    }
}
