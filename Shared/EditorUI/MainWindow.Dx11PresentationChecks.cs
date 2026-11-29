using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Media3D;
namespace ServoAnimator;
public partial class MainWindow
{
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
            check(renderer.CompletedPresentations>0,"The Direct3D shared-surface path completes and presents real GPU frames while holding the WPF image lock.");
            long firstRun=renderer.CompletedPresentations;
            host.Width=520;host.Height=350;host.UpdateLayout();PumpStartupTask(Task.Delay(80));
            for(int i=0;i<4;i++){renderer.Synchronize(scene,camera,520,350);renderer.RenderFrame();PumpStartupTask(Task.Delay(20));}
            check(renderer.CompletedPresentations>firstRun,"A resized/recreated shared surface resumes presenting instead of waiting forever for an initial image.");
            check(!Dx11Viewport.PresentationMustFallback(TimeSpan.FromMilliseconds(1999)) && Dx11Viewport.PresentationMustFallback(TimeSpan.FromSeconds(2)),"An unavailable Direct3D surface has a bounded recovery period before WPF fallback.");
            check(double.IsFinite(renderer.CompletionMilliseconds)&&renderer.RenderedFrames>=renderer.CompletedPresentations,"Frame completion is confirmed on the GPU before the shared image is released.");
        }
        finally{host.Close();}
    }
}
