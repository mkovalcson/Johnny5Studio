using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using ServoAnimator;

internal static partial class Program
{
    private static void Dx11IdlePresentationChecks()
    {
        var app = new App(); app.InitializeComponent(); DisableTestStartup(app);
        Exception failure = null;
        app.Dispatcher.BeginInvoke(async () =>
        {
            RobotHeadView view = null; Window window = null;
            try
            {
                view = new RobotHeadView(deferModelLoad:true);
                string model=Path.GetFullPath("Config/Models/Robots/Johnny5Mix/johnny5_head.urdf");
                view.InstallModel(model,UrdfScene.Load(model),new UrdfFraming {Distance=5.3,VerticalPercent=-50});
                view.SetServoConfiguration(ServoConfiguration.CreateDefault());
                view.SetUrdfDriveEnabled(true); view.SetCollisionWarningsEnabled(false);
                var settings=UrdfConfiguration.CreateDefault();
                settings.Rendering.SelectedRenderer=UrdfRenderer.Direct3D11;
                settings.Rendering.KeepRenderingWhileIdle=false;
                view.SetUrdfConfiguration(settings);
                view.PrepareExportView(); view.SetExportBackground(Brushes.White);
                window=new Window {Content=view,Width=900,Height=650,Title="Timeline seek idle-render verification",ShowInTaskbar=false};
                window.Show(); await Task.Delay(1500);
                Check(view.ActiveRenderer==UrdfRenderer.Direct3D11,"Hardware DX11 is active for idle rendering checks: "+view.RendererError);
                Console.WriteLine("Adapter: "+view.RendererAdapter);
                byte[] Capture(string name)
                {
                    var pixels=WindowCapture.CaptureClient(window,out int width,out int height);
                    Check(pixels!=null,"Capture Direct3D presentation "+name);
                    var bitmap=BitmapSource.Create(width,height,96,96,PixelFormats.Bgr32,null,pixels,width*4);
                    var encoder=new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(bitmap));
                    using var file=File.Create(Path.Combine(PreviewDirectory("idle-seek-previews"),name+".png"));encoder.Save(file);
                    return pixels;
                }
                Directory.CreateDirectory(PreviewDirectory("idle-seek-previews"));
                foreach(int pose in new[]{0,75,-30,0})
                {
                    long before=view.Dx11RenderedFrames;
                    // Apply targets just as SetCursor does, then explicitly settle presentation.
                    view.SnapCalibratedMotion=true;
                    view.SetServo(ServoNames.B_ShoulderHugRight,pose);
                    view.SetServo(ServoNames.B_ElbowRight,Math.Abs(pose));
                    view.SnapCalibratedMotion=false;
                    view.RequestSettledPreviewFrame();
                    await Task.Delay(650);
                    Check(view.Dx11RenderedFrames-before>=6,"Timeline pose completes multiple presentation frames before idle");
                    long settled=view.Dx11RenderedFrames;
                    var idle=Capture("pose-"+pose+"-idle");
                    await Task.Delay(200);
                    Check(view.Dx11RenderedFrames==settled,"Timeline seek returns to idle with continuous rendering disabled");
                    UrdfRenderLoop.Current.SetContinuousRendering(view,true);
                    await Task.Delay(350);
                    var reference=Capture("pose-"+pose+"-continuous");
                    int changed=Enumerable.Range(0,idle.Length/4).Count(i=>Enumerable.Range(0,3).Any(c=>Math.Abs(idle[i*4+c]-reference[i*4+c])>2));
                    Console.WriteLine($"Pose {pose}: settled draws={settled-before}, pixels differing from continuous reference={changed}");
                    Check(changed<=32,"Idle seek image matches the fully rendered continuous reference");
                    UrdfRenderLoop.Current.SetContinuousRendering(view,false);
                }
            }
            catch(Exception error) {failure=error;}
            finally {window?.Close();app.Shutdown();}
        });
        app.Run(); if(failure!=null)throw failure;
    }
}
