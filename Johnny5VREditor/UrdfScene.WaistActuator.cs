using System.Windows.Media.Media3D;
using System.Xml.Linq;

namespace ServoAnimator;

internal sealed partial class UrdfScene
{
    private ShoulderLaserMotion _shoulderLaser;

    private readonly List<(PlanarActuator Geometry, UrdfJoint Pivot, UrdfJoint Slide)> _planarActuators = new();

    private void InitializePlanarActuators(XElement robot)
    {
        foreach (var actuator in PlanarActuator.ReadAll(robot))
        {
            if (_links.ContainsKey(actuator.AnchorLink)
                && _joints.TryGetValue(actuator.PivotJoint, out var pivot)
                && _joints.TryGetValue(actuator.SlideJoint, out var slide)
                && _joints.ContainsKey(actuator.DriveJoint))
                _planarActuators.Add((actuator, pivot, slide));
        }
        _shoulderLaser = ShoulderLaserMotion.Read(robot);
        UpdatePlanarActuators();
    }

    private double UpdateActuatorMount(PlanarActuator geometry, Matrix3D basis, Matrix3D inverseBasis)
    {
        if (!geometry.HasTransition || !_joints.TryGetValue(geometry.DeploymentJoint, out var deployment)
            || !_links.ContainsKey(geometry.DeployedAnchorLink)
            || !_parentJointByChild.TryGetValue(geometry.AnchorLink, out var mount))
            return 0;

        var stowed = mount.OriginMatrix;
        stowed.Append(TreadLinkWorld(mount.ParentLink));
        if (!stowed.HasInverse)
            return 0;

        double weight = PlanarActuator.DeploymentWeight(deployment.Position, deployment.LowerLimit, deployment.UpperLimit);
        var output = _links[geometry.AnchorLink];
        if (weight == 0 && !geometry.HasConstrainedSpan)
        {
            output.Transform = Transform3D.Identity;
            return 0;
        }

        var pose = FallApartMath.Blend(stowed, TreadLinkWorld(geometry.DeployedAnchorLink), weight);
        if (geometry.HasConstrainedSpan)
        {
            var local = inverseBasis.Transform(new Point3D(pose.OffsetX, pose.OffsetY, pose.OffsetZ));
            double scale = geometry.ArcScale(local.X, local.Z, weight);
            var pin = basis.Transform(scale > 0
                ? new Point3D(local.X * scale, 0, local.Z * scale)
                : new Point3D(0, 0, geometry.SpanAt(weight)));
            pose.OffsetX = pin.X;
            pose.OffsetY = pin.Y;
            pose.OffsetZ = pin.Z;
        }
        stowed.Invert();
        pose.Append(stowed);
        output.Transform = new MatrixTransform3D(pose);
        return weight;
    }

    private void UpdatePlanarActuators(string changedJoint = null)
    {
        UpdateShoulderLaser(changedJoint);
        foreach (var (geometry, pivot, slide) in _planarActuators)
        {
            if (changedJoint != null && changedJoint != geometry.DriveJoint
                && changedJoint != geometry.DeploymentJoint)
                continue;
            var basis = pivot.OriginMatrix;
            // Root-child placement is applied after the joint origin in the rendered tree.
            if (_tipToeTransforms.TryGetValue(pivot.ChildLink, out var placement))
                basis.Append(placement.Matrix);
            basis.Append(TreadLinkWorld(pivot.ParentLink));
            if (!basis.HasInverse)
                continue;
            var inverseBasis = basis;
            inverseBasis.Invert();
            double weight = UpdateActuatorMount(geometry, basis, inverseBasis);
            if (!TryTransformLinkPoint(geometry.AnchorLink, new Point3D(), out var anchor))
                continue;
            var target = inverseBasis.Transform(anchor);
            if (!geometry.TrySolve(target.X, target.Z, out double swivel, out double travel, weight))
                continue;

            pivot.SetPosition(swivel);
            slide.SetPosition(travel);
            if (_mimicFollowers.ContainsKey(geometry.SlideJoint))
                ApplyMimicFollowers(geometry.SlideJoint, new HashSet<string>(StringComparer.Ordinal));
        }
    }

    private void UpdateShoulderLaser(string changedJoint)
    {
        if (_shoulderLaser is not { } motion || (changedJoint != null && !motion.Handles(changedJoint)))
            return;

        var chest = _joints[motion.ChestJoint];
        if (chest.Position > motion.ChestStop)
        {
            chest.SetPosition(motion.ChestStop);
            ApplyMimicFollowers(motion.ChestJoint, new HashSet<string>(StringComparer.Ordinal));
        }

        var (hinge, slide) = motion.Resolve(chest.Position, _joints[motion.RequestJoint].Position);
        _joints[motion.HingeJoint].SetPosition(hinge);
        _joints[motion.SlideJoint].SetPosition(slide);
        ApplyMimicFollowers(motion.SlideJoint, new HashSet<string>(StringComparer.Ordinal));
    }

}
