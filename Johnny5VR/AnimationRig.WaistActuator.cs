using System.Numerics;
using ServoAnimator;

namespace Johnny5VR;

internal sealed partial class AnimationRig
{
    private readonly ShoulderLaserMotion shoulderLaser;
    private readonly (PlanarActuator Geometry, Joint Pivot, Joint[] SlideFollowers)[] planarActuators;

    private void SolvePlanarActuators(Func<string, Matrix4x4> world, Dictionary<string, double> values, Dictionary<string, Matrix4x4> custom)
    {
        foreach (var (geometry, pivot, followers) in planarActuators)
        {
            var basis = pivot.Origin * custom.GetValueOrDefault(pivot.Child, Matrix4x4.Identity) * world(pivot.Parent);
            if (!Matrix4x4.Invert(basis, out var inverseBasis))
                continue;
            double weight = UpdateActuatorMount(geometry, world, values, custom, basis, inverseBasis);
            var target = Vector3.Transform(world(geometry.AnchorLink).Translation, inverseBasis);
            if (!geometry.TrySolve(target.X, target.Z, out double swivel, out double travel, weight))
                continue;

            values[geometry.PivotJoint] = swivel;
            values[geometry.SlideJoint] = travel;
            foreach (var follower in followers)
                values[follower.Name] = travel * follower.Multiplier + follower.Offset;
        }
    }

    private double UpdateActuatorMount(PlanarActuator geometry, Func<string, Matrix4x4> world,
        Dictionary<string, double> values, Dictionary<string, Matrix4x4> custom, Matrix4x4 basis, Matrix4x4 inverseBasis)
    {
        if (!geometry.HasTransition || !joints.TryGetValue(geometry.AnchorLink, out var mount)
            || !indices.ContainsKey(geometry.DeployedAnchorLink)
            || !jointsByName.TryGetValue(geometry.DeploymentJoint, out var deployment))
            return 0;

        double amount = values.GetValueOrDefault(deployment.Name);
        float weight = (float)PlanarActuator.DeploymentWeight(amount, deployment.Lower, deployment.Upper);
        if (weight == 0 && !geometry.HasConstrainedSpan)
            return 0;

        var parent = world(mount.Parent);
        var stowed = mount.Origin * parent;
        if (Matrix4x4.Invert(mount.Origin, out var inverseOrigin) && Matrix4x4.Invert(parent, out var inverseParent))
        {
            var pose = BakedFallApart.Blend(stowed, world(geometry.DeployedAnchorLink), weight);
            if (geometry.HasConstrainedSpan)
            {
                var local = Vector3.Transform(pose.Translation, inverseBasis);
                float scale = (float)geometry.ArcScale(local.X, local.Z, weight);
                var pin = scale > 0
                    ? new Vector3(local.X * scale, 0, local.Z * scale)
                    : new Vector3(0, 0, (float)geometry.SpanAt(weight));
                pose.Translation = Vector3.Transform(pin, basis);
            }
            custom[geometry.AnchorLink] = inverseOrigin * pose * inverseParent;
        }
        return weight;
    }
}
