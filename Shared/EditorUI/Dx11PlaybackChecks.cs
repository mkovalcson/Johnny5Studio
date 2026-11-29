using System.Diagnostics;
using System.IO;
using System.Text.Json;
namespace ServoAnimator;
internal static class Dx11PlaybackChecks
{
    internal static void Run(string model,string report)
    {
        var app=new App();app.InitializeComponent();app.ShutdownMode=System.Windows.ShutdownMode.OnExplicitShutdown;
        try
        {
            var scene=UrdfScene.Load(model);using var mirror=new Dx11SceneMirror();mirror.Synchronize(scene.RootModel);
            var samples=new List<object>();
            for(int i=0;i<48;i++)
            {
                var watch=Stopwatch.StartNew();scene.SetTreadTravel(i*.007,-i*.007);double tread=watch.Elapsed.TotalMilliseconds;
                watch.Restart();scene.SetCasterSwivel(i*3,i*.005,-i*.005);double caster=watch.Elapsed.TotalMilliseconds;
                long before=mirror.GeometryUpdates;watch.Restart();mirror.Synchronize(scene.RootModel);
                samples.Add(new{frame=i,treadMilliseconds=tread,casterMilliseconds=caster,syncMilliseconds=watch.Elapsed.TotalMilliseconds,geometryUpdates=mirror.GeometryUpdates-before,meshCount=mirror.MeshCount});
            }
            File.WriteAllText(report,JsonSerializer.Serialize(samples,new JsonSerializerOptions{WriteIndented=true}));
        }
        finally{app.Shutdown();}
    }
}
