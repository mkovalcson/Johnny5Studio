using System.Numerics;

namespace Johnny5VR;

/// <summary>Where URDF TV Front takes the viewer: standing at <see cref="Feet"/> (only its horizontal position is
/// used; the tracked floor height is kept) looking at <see cref="LookAt"/>. <see cref="Key"/> identifies the TV Front.</summary>
internal sealed record TvViewRequest(double Weight,Vector3 Feet,Vector3 LookAt,double Key);

internal sealed partial class VrSession
{
    /// <summary>Set by the viewer each frame while a TV Front/Return is in effect; null otherwise.</summary>
    internal TvViewRequest? Tv;
    private Matrix4x4? tvBase,tvTarget;
    private double tvKey=double.NaN;

    /// <summary>Blend the room's virtual origin from where the viewer was toward the TV shot. The shot is worked
    /// out once per TV Front from the head pose at that moment, so looking around never drags the view. When the
    /// TV is released the viewer is put back exactly where they were.</summary>
    private void StepTv(Matrix4x4 head)
    {
        if(Tv is not {Weight:>0} view)
        {
            if(tvBase is {} restore){locomotion.Restore(restore);tvBase=null;tvTarget=null;tvKey=double.NaN;}
            return;
        }
        tvBase??=locomotion.Origin;
        if(tvTarget==null||!view.Key.Equals(tvKey))
        {
            var shot=new Locomotion();shot.Restore(tvBase.Value);
            shot.Teleport(head,view.Feet with{Y=tvBase.Value.Translation.Y},view.LookAt);
            tvTarget=shot.Origin;tvKey=view.Key;
        }
        locomotion.Restore(Blend(tvBase.Value,tvTarget.Value,(float)Math.Clamp(view.Weight,0,1)));
    }

    internal static Matrix4x4 Blend(Matrix4x4 from,Matrix4x4 to,float t)
    {
        if(t<=0)return from;if(t>=1)return to;
        Matrix4x4.Decompose(from,out _,out var a,out var pa);Matrix4x4.Decompose(to,out _,out var b,out var pb);
        return Matrix4x4.CreateFromQuaternion(Quaternion.Slerp(a,b,t))*Matrix4x4.CreateTranslation(Vector3.Lerp(pa,pb,t));
    }
}
