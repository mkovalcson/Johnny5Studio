using System.IO;
using System.Windows.Media.Media3D;
namespace ServoAnimator;
internal sealed partial class UrdfScene
{
    internal static void CheckVrTreadStartup(Action<bool,string> check)
    {
        var mesh=new MeshGeometry3D();
        var left=new TreadLayer{Visual=new GeometryModel3D{Geometry=mesh}};
        var right=new TreadLayer{Visual=new GeometryModel3D{Geometry=mesh}};
        var scene=new UrdfScene{_treadLeft=new TreadSide(),_treadRight=new TreadSide(),_treadPhases=2,_treadStep=.01};
        scene._treadLeft.Layers.Add(left);scene._treadRight.Layers.Add(right);
        check(scene.VrTreadState()==null&&ReferenceEquals(left.Visual.Geometry,mesh)&&ReferenceEquals(right.Visual.Geometry,mesh),"Deferred tread export preserves both static belts while animation frames are absent.");
        left.Frames=[mesh,mesh];
        check(scene.VrTreadState()==null,"A partially loaded pair of tread animations cannot break the live VR scene connection.");
        right.Frames=[mesh,mesh];scene._treadLeft.LastDistance=.12;scene._treadRight.LastDistance=-.04;
        var exported=scene.VrTreadState();
        check(exported is {} state&&state.Layers.Length==2&&state.Layers.All(l=>l.Frames.Length==2)&&state.Left==.12&&state.Right==-.04,"Both tread animations and current travel become available after loading completes.");
    }
}
internal static class VrTreadStartupChecks
{
    internal static void Append(string report)
    {
        int count=0;
        UrdfScene.CheckVrTreadStartup((valid,message)=>{if(!valid)throw new InvalidOperationException(message);File.AppendAllLines(report,["PASS: "+message]);count++;});
        File.AppendAllLines(report,[$"PASS: {count} deferred-track startup regression checks."]);
    }
}
