using System.Globalization;
using System.Numerics;
using System.Xml.Linq;

namespace Johnny5VR;

internal sealed partial class AnimationRig
{
    private sealed record NeckLiftLinkage(Joint Follower, string Anchor, string Rod, Matrix4x4 RodOrigin,
        Matrix4x4 InverseRodOrigin, Vector3 Direction, Vector3 StretchAxis, Vector3 StretchPivot,
        float RestLength, float SleeveLength);

    private readonly NeckLiftLinkage? neckLiftLinkage;

    private NeckLiftLinkage? ReadNeckLiftLinkage(XElement robot)
    {
        var metadata = robot.Element("johnny5_neck_linkage");
        if ((string?)metadata?.Attribute("version") != "1") return null;

        string? followerName = (string?)metadata.Attribute("frontJoint");
        string? anchor = (string?)metadata.Attribute("anchorLink");
        string? rod = (string?)metadata.Attribute("rodLink");
        var follower = joints.Values.FirstOrDefault(j => j.Name == followerName);
        if (follower is null || anchor is null || !indices.ContainsKey(anchor)
            || rod is null || !joints.TryGetValue(rod, out var rodJoint)
            || !Matrix4x4.Invert(rodJoint.Origin, out var inverseRodOrigin)) return null;

        bool ReadVector(string key, out Vector3 vector)
        {
            var parts = ((string?)metadata.Attribute(key) ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries);
            vector = Vector3.Zero;
            if (parts.Length != 3) return false;
            if (!float.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out float x)
                || !float.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out float y)
                || !float.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out float z)) return false;
            vector = new(x, y, z);
            return float.IsFinite(vector.LengthSquared());
        }

        bool ReadLength(string key, out float value) =>
            float.TryParse((string?)metadata.Attribute(key), NumberStyles.Float, CultureInfo.InvariantCulture, out value)
            && float.IsFinite(value);

        if (!ReadVector("direction", out var direction) || direction.LengthSquared() < 1e-12f
            || !ReadVector("stretchAxis", out var axis) || axis.LengthSquared() < 1e-12f
            || !ReadVector("stretchPivot", out var pivot)
            || !ReadLength("restLength", out float restLength) || restLength <= .001f
            || !ReadLength("sleeveLength", out float sleeveLength) || sleeveLength < 0) return null;

        return new(follower, anchor, rod, rodJoint.Origin, inverseRodOrigin,
            Vector3.Normalize(direction), Vector3.Normalize(axis), pivot, restLength, sleeveLength);
    }

    private void SolveNeckLift(Func<string, Matrix4x4> world, Dictionary<string, double> jointValues,
        Dictionary<string, Matrix4x4> custom)
    {
        if (neckLiftLinkage is not { } lift) return;
        Vector3 anchor = world(lift.Anchor).Translation;
        if (!Matrix4x4.Invert(lift.Follower.Origin * world(lift.Follower.Parent), out var inverse)) return;
        var target = Vector3.Transform(anchor, inverse);
        float length = target.Length();
        if (!float.IsFinite(length) || length <= lift.SleeveLength + .001f) return;

        target /= length;
        var axis = Vector3.Normalize(lift.Follower.Axis);
        double angle = Math.Atan2(Vector3.Dot(axis, Vector3.Cross(lift.Direction, target)), Vector3.Dot(lift.Direction, target));
        jointValues[lift.Follower.Name] = Math.Clamp(angle, lift.Follower.Lower, lift.Follower.Upper);

        // Extend the rod along its local axis with its upper end fixed at the sleeve.
        var u = lift.StretchAxis;
        float k = (length - lift.SleeveLength) / lift.RestLength - 1;
        var stretch = new Matrix4x4(
            1 + k*u.X*u.X, k*u.X*u.Y, k*u.X*u.Z, 0,
            k*u.Y*u.X, 1 + k*u.Y*u.Y, k*u.Y*u.Z, 0,
            k*u.Z*u.X, k*u.Z*u.Y, 1 + k*u.Z*u.Z, 0,
            0, 0, 0, 1);
        stretch.Translation = lift.StretchPivot - Vector3.Transform(lift.StretchPivot, stretch);
        custom[lift.Rod] = lift.InverseRodOrigin * stretch * lift.RodOrigin;
    }
}
