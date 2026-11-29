namespace ServoAnimator;
public partial class MainWindow
{
    private void CheckPreviewSettling(Action<bool,string> check)
    {
        bool Idle(double ms,bool dragging,bool drew,int frames) => RobotHeadView.CanIdleAfterDx11Interaction(TimeSpan.FromMilliseconds(ms),dragging,drew,frames);
        check(!Idle(300,false,true,1) && !Idle(300,false,true,5),"A changed Direct3D preview finishes its presentation draws before idling.");
        check(!Idle(199,false,true,6) && Idle(200,false,true,6),"A completed preview allows the surface to settle, then returns to idle.");
        check(!Idle(1200,true,true,20),"An active camera drag keeps the preview rendering.");
        check(Idle(1000,false,false,0),"An unavailable Direct3D surface releases the render loop after its timeout.");
    }
}
