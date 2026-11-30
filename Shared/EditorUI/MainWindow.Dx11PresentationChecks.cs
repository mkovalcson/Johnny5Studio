using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Media3D;
namespace ServoAnimator;
public partial class MainWindow
{
    private static void CheckPresentationStall(Action<bool,string> check)
    {
        long Ticks(double ms)=>(long)(ms*System.Diagnostics.Stopwatch.Frequency/1000);
        bool Run(double frameMs,double untilMs,TimeSpan limit,double gapAtMs=-1,double gapMs=0)
        {
            var stall=new PresentationStall();bool fell=false;
            for(double t=0;t<=untilMs && !fell;t+=frameMs)
            {
                double at=gapAtMs>=0 && t>=gapAtMs?t+gapMs:t;
                fell=stall.Defer(Ticks(at),limit);
            }
            return fell;
        }
        check(!Run(16.7,1990,PresentationStall.FailureLimit) && Run(16.7,2050,PresentationStall.FailureLimit),
            "A Direct3D surface that keeps failing every frame falls back to WPF after two seconds.");
        var stalled=new PresentationStall();
        bool afterStall=stalled.Defer(Ticks(0),PresentationStall.FailureLimit)|stalled.Defer(Ticks(3000),PresentationStall.FailureLimit);
        check(!afterStall && stalled.Attempts==1,"One missed frame followed by a three-second UI stall does not fall back; the stall restarts the count.");
        check(!Run(16.7,3000,PresentationStall.FailureLimit,1000,400),"A 400 ms pause in rendering restarts the two-second count instead of adding to it.");
        var few=new PresentationStall();bool slow=false;
        for(int i=0;i<40;i++)slow|=few.Defer(Ticks(i*200),PresentationStall.FailureLimit);
        check(!slow,"Forty failures spread over eight seconds, five per second, are not enough attempts to fall back.");
        var reset=new PresentationStall();
        for(int i=0;i<100;i++)reset.Defer(Ticks(i*16.7),PresentationStall.FailureLimit);
        reset.Ready();
        check(reset.Attempts==0 && !reset.Defer(Ticks(1700),PresentationStall.FailureLimit),"A presented frame clears the failure count.");
    }
    private static void CheckSharedFramePresentation(Action<bool,string> check)
    {
        using var renderer=new Dx11Viewport();
        var scene=new Model3DGroup();scene.Children.Add(new AmbientLight(Colors.White));
        var mesh=new MeshGeometry3D{Positions=new(){new(0,-.5,0),new(0,.5,0),new(0,0,1)},TriangleIndices=new(){0,1,2}};
        mesh.Freeze();var body=new GeometryModel3D(mesh,new DiffuseMaterial(Brushes.Blue));body.BackMaterial=body.Material;scene.Children.Add(body);
        var camera=new PerspectiveCamera(new(3,0,.4),new(-3,0,0),new(0,0,1),45){NearPlaneDistance=.01,FarPlaneDistance=100};
        var host=new Window{Content=renderer.View,Width=320,Height=240,Left=-20000,Top=-20000,ShowActivated=false,ShowInTaskbar=false,WindowStyle=WindowStyle.None};
        try
        {
            host.Show();host.UpdateLayout();renderer.Synchronize(scene,camera,320,240);renderer.RenderFrame();PumpStartupTask(Task.Delay(80));
            for(int i=0;i<8;i++)
            {
                body.Transform=new TranslateTransform3D(0,i*.01,0);
                renderer.Synchronize(scene,camera,320,240);renderer.RenderFrame();PumpStartupTask(Task.Delay(20));
            }
            check(renderer.CompletedPresentations>0,"The Direct3D shared-surface path completes and presents real GPU frames through the Helix image host.");
            long firstRun=renderer.CompletedPresentations;
            host.Width=520;host.Height=350;host.UpdateLayout();PumpStartupTask(Task.Delay(80));
            for(int i=0;i<4;i++){renderer.Synchronize(scene,camera,520,350);renderer.RenderFrame();PumpStartupTask(Task.Delay(20));}
            check(renderer.CompletedPresentations>firstRun,"A resized/recreated shared surface resumes presenting instead of waiting forever for an initial image.");
            CheckPresentationStall(check);
            check(double.IsFinite(renderer.CompletionMilliseconds)&&renderer.RenderedFrames>=renderer.CompletedPresentations,"Frame completion is confirmed on the GPU for each reported presentation.");
        }
        finally{host.Close();}
    }
}
