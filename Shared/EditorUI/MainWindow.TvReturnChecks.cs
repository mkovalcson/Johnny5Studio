using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using H = HelixToolkit.Wpf.SharpDX;
namespace ServoAnimator;
public partial class MainWindow
{
    private void CheckTvReturn(Action<bool,string> check)
    {
        var transform=new TranslateTransform3D();
        var part=new GeometryModel3D(PrimitiveMeshes.Box(1,1,1),new DiffuseMaterial(Brushes.Silver)) {Transform=transform};
        var robot=new Model3DGroup();robot.Children.Add(part);
        var root=new Model3DGroup();root.Children.Add(robot);
        using var mirror=new Dx11SceneMirror();mirror.Synchronize(root);
        var graph=(H.GroupModel3D)mirror.Root.Children[0];var retained=graph.Children[0];
        long uploads=mirror.GeometryUpdates;int meshes=mirror.MeshCount;
        for(int i=0;i<3;i++)
        {
            mirror.SetModelVisible(robot,false);mirror.Synchronize(root);
            check(root.Children.Contains(robot) && retained.Visibility==Visibility.Collapsed && ReferenceEquals(retained,graph.Children[0]),
                "TV mode hides the resident robot subtree without removing its scene nodes.");
            transform.OffsetX=i+.5;mirror.Synchronize(root);
            mirror.SetModelVisible(robot,true);mirror.Synchronize(root);
            check(retained.Visibility==Visibility.Visible && ReferenceEquals(retained,graph.Children[0]) && mirror.GeometryUpdates==uploads && mirror.MeshCount==meshes,
                "TV Return reuses the robot's geometry and nodes without another upload.");
        }
        check(ReferenceEquals(((H.GroupModel3D)retained).Children[0].Transform,transform) && transform.OffsetX==2.5,
            "The retained robot resumes with its current pose after hidden updates.");
        root.Children.Clear();var replacement=new Model3DGroup();root.Children.Add(replacement);mirror.Synchronize(root);mirror.SetModelVisible(replacement,false);
        check(!ReferenceEquals(retained,graph.Children[0]) && graph.Children[0].Visibility==Visibility.Collapsed,
            "Changing models replaces the visibility target instead of retaining the previous robot.");
        var commands=new[]{
            new ServoCommand {Servo=ServoNames.TvFront,OffsetSeconds=153.259,TextValue=new TvFrontCommand{Seconds=3}.ToJson()},
            new ServoCommand {Servo=ServoNames.TvReturn,OffsetSeconds=162.506,TextValue=new TvReturnCommand{Seconds=3}.ToJson()}
        };
        check(TvTimeline.StateAt(commands,162.606).Weight<1 && !TvTimeline.StateAt(commands,165.506).Active,
            "The reported TV Return starts immediately and completes its three-second glide without an added hold.");
    }
}
