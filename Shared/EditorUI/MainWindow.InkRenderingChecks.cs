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
        CheckIncrementalInk(check);
    }
    // Writing for a minute: two markers, lifting between letters. The strokes and meshes kept from frame to frame
    // must match ones built from scratch, and adding ink must not rebuild what is already on the board.
    private static void CheckIncrementalInk(Action<bool,string> check)
    {
        var board=new UrdfWritingSurface("board",new(0,0,0),new(1,0,0),new(0,1,0),new(0,0,1),2,2);
        IReadOnlyList<UrdfWritingSurface> boards=new[]{board};
        IEnumerable<(string Id,Point3D Nib,Color Color,IReadOnlyList<UrdfWritingSurface> Surfaces)> Writing(double t)
        {
            // Pen down for 0.8 s, up for 0.2 s; the red marker starts writing at 20 s.
            Point3D Nib(double phase,double y0)=>new(t%1<.8?0:.05,y0+.3*Math.Sin(t*2.1+phase),-.6+t/50+.02*Math.Cos(t*9+phase));
            yield return ("blue",Nib(0,-.4),Colors.Blue,boards);
            if(t>=20)yield return ("red",Nib(1,.4),Colors.Red,boards);
        }
        static string Shape(IReadOnlyList<UrdfInkStroke> strokes)=>string.Join("|",strokes.Select(s=>s.Color+":"+string.Join(";",s.Points)));
        var kept=new UrdfInkRecorder();var mesh=new UrdfInkMesh();
        bool same=true;int meshesBefore=0,lastUpdates=0;
        for(double t=0;t<=60;t+=1/60d)
        {
            kept.Extend(t,Writing,double.PositiveInfinity);
            var strokes=kept.Strokes(t);
            if(Math.Abs(t%10)<1/120d||t>59.99){var fresh=new UrdfInkRecorder();fresh.Extend(t,Writing,double.PositiveInfinity);same&=Shape(strokes)==Shape(fresh.Strokes(t));}
            if(strokes.Count>0&&strokes.Sum(s=>s.Points.Count)>1){meshesBefore=mesh.MeshUpdates;mesh.Update(strokes);lastUpdates=Math.Max(lastUpdates,mesh.MeshUpdates-meshesBefore);}
        }
        var final=kept.Strokes(60);
        check(same&&kept.StrokeRestarts==0,"Strokes kept from frame to frame match strokes worked out from the first sample.");
        check(mesh.Rebuilds==0&&lastUpdates<=4,$"Adding ink rebuilds only the newest meshes, never the whole board (rebuilds {mesh.Rebuilds}, at most {lastUpdates} meshes in one frame).");
        Point3D[] Positions(UrdfInkMesh m)=>m.Root.Children.Cast<GeometryModel3D>().SelectMany(g=>((MeshGeometry3D)g.Geometry).Positions).OrderBy(p=>p.X).ThenBy(p=>p.Y).ThenBy(p=>p.Z).ToArray();
        var whole=new UrdfInkMesh();whole.Update(final);
        check(mesh.QuadCount==whole.QuadCount&&Positions(mesh).SequenceEqual(Positions(whole))&&mesh.Root.Children.Count==whole.Root.Children.Count,
            $"Ink built a frame at a time is the same geometry as ink built at once ({mesh.QuadCount} quads in {mesh.Root.Children.Count} meshes).");
        check(mesh.Root.Children.Cast<GeometryModel3D>().All(g=>((MeshGeometry3D)g.Geometry).Positions.Count<=UrdfInkMesh.ChunkQuads*4)&&mesh.Root.Children.Count>2,
            "Long writing is split into bounded meshes.");
        var back=kept.Strokes(30);mesh.Update(back);
        var fresh30=new UrdfInkRecorder();fresh30.Extend(30,Writing,double.PositiveInfinity);
        var whole30=new UrdfInkMesh();whole30.Update(fresh30.Strokes(30));
        check(kept.StrokeRestarts==1&&Shape(back)==Shape(fresh30.Strokes(30))&&mesh.Rebuilds==1&&Positions(mesh).SequenceEqual(Positions(whole30)),
            "Seeking backward hides later ink: strokes and meshes are worked out again and match ink written only that far.");
        var forward=kept.Strokes(60);mesh.Update(forward);
        check(Shape(forward)==Shape(final)&&Positions(mesh).SequenceEqual(Positions(new Func<UrdfInkMesh>(()=>{var m=new UrdfInkMesh();m.Update(final);return m;})())),
            "Playing forward again after a seek back restores the same ink.");
        var empty=new UrdfInkMesh();empty.Update(final);empty.Update(Array.Empty<UrdfInkStroke>());
        check(empty.Root.Children.Count==0&&empty.QuadCount==0,"Ink cleared by the timeline leaves no meshes.");
    }
}
