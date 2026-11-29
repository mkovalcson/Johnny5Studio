using System.Collections.Specialized;
using System.Windows.Media;
using System.Windows.Media.Media3D;
namespace ServoAnimator;
public partial class MainWindow
{
    private void CheckInkRendering(Action<bool,string> check)
    {
        var source=new Model3DGroup();var robot=new Model3DGroup();source.Children.Add(robot);
        using(var mirror=new Dx11SceneMirror())
        {
            mirror.Synchronize(source);
            var graph=(HelixToolkit.Wpf.SharpDX.GroupModel3D)mirror.Root.Children[0];
            var original=graph.Children[0];int resets=0;
            ((INotifyCollectionChanged)graph.Children).CollectionChanged+=(_,e)=>{if(e.Action==NotifyCollectionChangedAction.Reset)resets++;};
            var ink=new Model3DGroup();source.Children.Add(ink);mirror.Synchronize(source);
            source.Children.Remove(ink);source.Children.Add(new Model3DGroup());mirror.Synchronize(source);
            check(resets==0&&ReferenceEquals(original,graph.Children[0]),"Ink updates preserve the live robot GPU subtree without resetting the scene group.");
        }
        MeshGeometry3D FrozenTriangle(double x)
        {
            var mesh=new MeshGeometry3D {Positions=new(){new(x,0,0),new(x+.01,0,0),new(x,.01,0)},TriangleIndices=new(){0,1,2}};mesh.Freeze();return mesh;
        }
        var largeRobot=new Model3DGroup();
        var sharedMaterial=new DiffuseMaterial(Brushes.Gray);sharedMaterial.Freeze();
        for(int i=0;i<280;i++)largeRobot.Children.Add(new GeometryModel3D(FrozenTriangle(i),sharedMaterial));
        var treadFrames=Enumerable.Range(0,12).Select(i=>FrozenTriangle(i/10d)).ToArray();
        var tread=new GeometryModel3D(treadFrames[0],sharedMaterial);largeRobot.Children.Add(tread);
        using(var mirror=new Dx11SceneMirror())
        {
            mirror.Synchronize(largeRobot);
            foreach(var frame in treadFrames){tread.Geometry=frame;mirror.Synchronize(largeRobot);}
            long warmed=mirror.GeometryUpdates;
            foreach(var frame in treadFrames){tread.Geometry=frame;mirror.Synchronize(largeRobot);}
            check(mirror.GeometryUpdates==warmed,"Animated frozen tread phases remain cached when the resident robot has more than 256 meshes.");
            for(int i=0;i<150;i++){tread.Geometry=FrozenTriangle(i);mirror.Synchronize(largeRobot);}
            check(mirror.MeshCount<=281+128,"The animation cache bounds unused meshes independently of resident robot geometry.");
        }
        var recorder=new UrdfInkRecorder();
        var surface=new UrdfWritingSurface("board",new(0,0,0),new(1,0,0),new(0,1,0),new(0,0,1),2,2);
        IEnumerable<(string Id,Point3D Nib,Color Color,IReadOnlyList<UrdfWritingSurface> Surfaces)> Sample(double time)
            =>new[]{("marker",new Point3D(0,time/2,0),Colors.Blue,(IReadOnlyList<UrdfWritingSurface>)new[]{surface})};
        recorder.Extend(.1,Sample,double.PositiveInfinity);
        recorder.ObserveLive(1,Sample(1));recorder.ObserveLive(1.03,Sample(1.03));
        var strokes=recorder.Strokes(1.03);
        check(strokes.Count==2&&Math.Abs(strokes[^1].Points[^1].Y-.515)<1e-8,"Live ink reaches the current nib immediately without drawing a line across an uncomputed history gap.");
        recorder.Extend(1.1,Sample,double.PositiveInfinity);
        var reference=new UrdfInkRecorder();reference.Extend(1.1,Sample,double.PositiveInfinity);
        check(recorder.Strokes(1.1).SelectMany(s=>s.Points).SequenceEqual(reference.Strokes(1.1).SelectMany(s=>s.Points)),"Completed ink catch-up replaces temporary live samples with the same deterministic timeline geometry.");
    }
}
