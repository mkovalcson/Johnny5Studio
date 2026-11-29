using System.Numerics;
using Johnny5.VrBridge;
namespace Johnny5VR;
internal sealed partial class Renderer
{
    internal void CheckNativeScale(Action<bool,string> check)
    {
        var mesh=new VrMesh(9001,false,[0,0,0,1,0,0,0,1,0],[0,0,1,0,0,1,0,0,1],[0,0,1,0,0,1],[0,1,2]);
        var material=new VrMaterial(9002,Vector4.One,Vector4.Zero,Vector4.Zero,1,0);
        var frame=new VrFrame(1,"scale check","Johnny5FullBody",-.5f,1.25f,0,[new(9003,mesh.Id,material.Id,Matrix4x4.Identity,true),new(9004,mesh.Id,material.Id,Matrix4x4.Identity,false)],[mesh],[material],[],[]);
        ApplyLive(frame,new ViewerSettings{Scale=2,RobotHeightMetres=3});
        var robot=livePalette[liveSlots[9003].Slot];var stage=livePalette[liveSlots[9004].Slot];
        check(Math.Abs(Vector3.TransformNormal(Vector3.UnitX,robot).Length()-1)<1e-6&&Math.Abs(Vector3.TransformNormal(Vector3.UnitX,stage).Length()-1)<1e-6,"Live VR preserves one-metre geometry for both robot and scenery despite legacy resize settings.");
        check(Math.Abs(poseHeight-1.25f)<1e-6,"The VR control layout uses the model's actual height instead of a six-foot target.");
        ClearLive();
    }
}
