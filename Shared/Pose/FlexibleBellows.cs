using System.Globalization;
using System.Numerics;
using System.Xml.Linq;

namespace ServoAnimator;

/// <summary>A rubber boot with its top attached to the chest and its lower ring attached to the waist flange.</summary>
public sealed class FlexibleBellows
{
    private readonly Vector3 forward, down, profileCenter, lowerCenter;
    private readonly float minHeight, maxHeight, lowerPitch;
    private readonly Matrix4x4 meshToChest, chestToFlange;
    private const float FixedLip = .052f;

    public string Visual { get; }
    public string Shell { get; }
    public string DriveJoint { get; }
    public string Flange { get; }
    public string LowerLink { get; }
    private readonly HashSet<string> lowerJoints;

    public bool Affects(string joint) => joint == DriveJoint || lowerJoints.Contains(joint);
    public int RingCount { get; }
    public Matrix4x4 MeshRest { get; }

    private FlexibleBellows(XElement element, XElement visual, Matrix4x4 shell, Matrix4x4 chest, Matrix4x4 flange)
    {
        Visual = (string)element.Attribute("visual");
        Shell = (string)element.Attribute("shell");
        DriveJoint = (string)element.Attribute("driveJoint");
        Flange = (string)element.Attribute("flange");
        LowerLink = (string)element.Attribute("lowerLink");
        lowerJoints = new HashSet<string>(((string)element.Attribute("lowerJoints") ?? "")
            .Split(' ', StringSplitOptions.RemoveEmptyEntries), StringComparer.Ordinal);
        RingCount = (int)element.Attribute("rings");
        if (RingCount < 2 || RingCount > 256) throw new InvalidDataException("Invalid bellows ring count.");
        forward = Vector(element, "axisForward");
        down = Vector(element, "axisDown");
        profileCenter = Vector(element, "profileCenter");
        lowerCenter = Vector(element, "lowerCenter");
        lowerPitch = Number(element, "lowerPitch");
        minHeight = Number(element, "minHeight");
        maxHeight = Number(element, "maxHeight");
        if (!(maxHeight > minHeight)) throw new InvalidDataException("Invalid bellows profile height.");
        MeshRest = Origin(visual.Element("origin")) * shell;
        meshToChest = MeshRest * Inverse(chest);
        chestToFlange = chest * Inverse(flange);
    }

    public static FlexibleBellows Read(XElement robot)
    {
        var element = robot.Element("johnny5_flexible_bellows");
        if (element == null) return null;

        string shell = (string)element.Attribute("shell"), flange = (string)element.Attribute("flange");
        string drive = (string)element.Attribute("driveJoint");
        var joints = robot.Elements("joint").ToDictionary(j => (string)j.Element("child").Attribute("link"));
        var joint = joints.Values.Single(j => (string)j.Attribute("name") == drive);
        var visual = robot.Elements("link").Single(l => (string)l.Attribute("name") == shell)
            .Elements("visual").Single(v => (string)v.Attribute("name") == (string)element.Attribute("visual"));
        Matrix4x4 Rest(string link)
        {
            var result = Matrix4x4.Identity;
            var visited = new HashSet<string>();
            while (joints.TryGetValue(link, out var part))
            {
                if (!visited.Add(link)) throw new InvalidDataException("Cyclic bellows attachment.");
                result *= Origin(part.Element("origin"));
                link = (string)part.Element("parent").Attribute("link");
            }
            return result;
        }

        return new FlexibleBellows(element, visual, Rest(shell), Rest((string)joint.Element("child").Attribute("link")), Rest(flange));
    }

    public int Ring(Vector3 meshPoint)
    {
        float fraction = (Vector3.Dot(meshPoint - profileCenter, down) - minHeight) / (maxHeight - minHeight);
        return Math.Clamp((int)MathF.Round(fraction * (RingCount - 1)), 0, RingCount - 1);
    }

    public void Fill(float pitch, Span<Matrix4x4> rings, Matrix4x4 lowerToFlange)
    {
        if (!float.IsFinite(pitch)) pitch = 0;
        var meshToFlange = meshToChest * Matrix4x4.CreateRotationY(pitch) * chestToFlange;
        var flangeToMesh = Inverse(meshToFlange);
        var localForward = Vector3.TransformNormal(forward, meshToFlange);
        var localDown = Vector3.TransformNormal(down, meshToFlange);
        float topPitch = MathF.Atan2(-localForward.Z, localForward.X);
        var top = Vector3.Transform(profileCenter + down * Height(FixedLip), meshToFlange);
        var lower = Vector3.Transform(lowerCenter, lowerToFlange);
        var topOrientation = Quaternion.CreateFromAxisAngle(Vector3.UnitY, topPitch);
        var lowerOrientation = Quaternion.Normalize(Quaternion.CreateFromRotationMatrix(
            Matrix4x4.CreateRotationY(lowerPitch) * lowerToFlange));
        var fromTop = Matrix4x4.CreateFromQuaternion(Quaternion.Conjugate(topOrientation));
        float length = Vector3.Distance(top, lower);
        var c1 = top + localDown * MathF.Min(.036f, .32f * length);
        var lowerDown = Vector3.Transform(-Vector3.UnitZ, lowerOrientation);
        var c2 = lower - lowerDown * MathF.Min(.032f, .24f * length);
        for (int i = 0; i < RingCount; i++)
        {
            float u = i / (float)(RingCount - 1);
            if (u <= FixedLip)
            {
                rings[i] = Matrix4x4.Identity;
                continue;
            }

            float t = (u - FixedLip) / (1 - FixedLip), s = 1 - t;
            var rotation = fromTop * Matrix4x4.CreateFromQuaternion(
                Quaternion.Slerp(topOrientation, lowerOrientation, t * t * (3 - 2 * t)));
            var center = s * s * s * top + 3 * s * s * t * c1 + 3 * s * t * t * c2 + t * t * t * lower;
            var oldCenter = Vector3.Transform(profileCenter + down * Height(u), meshToFlange);
            rings[i] = meshToFlange * Matrix4x4.CreateTranslation(-oldCenter) *
                rotation * Matrix4x4.CreateTranslation(center) * flangeToMesh;
        }
    }

    private float Height(float fraction) => minHeight + (maxHeight - minHeight) * fraction;

    private static float Number(XElement e, string name) => float.Parse((string)e.Attribute(name), CultureInfo.InvariantCulture);
    private static Vector3 Vector(XElement e, string name)
    {
        var text = (string)e?.Attribute(name);
        if (string.IsNullOrWhiteSpace(text)) return Vector3.Zero;
        var words = text.Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
        if (words.Length != 3) throw new InvalidDataException("Invalid bellows coordinate.");
        return new(float.Parse(words[0], CultureInfo.InvariantCulture), float.Parse(words[1], CultureInfo.InvariantCulture),
            float.Parse(words[2], CultureInfo.InvariantCulture));
    }

    private static Matrix4x4 Origin(XElement e)
    {
        var angles = Vector(e, "rpy");
        return Matrix4x4.CreateRotationX(angles.X) * Matrix4x4.CreateRotationY(angles.Y) *
            Matrix4x4.CreateRotationZ(angles.Z) * Matrix4x4.CreateTranslation(Vector(e, "xyz"));
    }

    private static Matrix4x4 Inverse(Matrix4x4 matrix) =>
        Matrix4x4.Invert(matrix, out var inverse) ? inverse : throw new InvalidDataException("Invalid bellows attachment frame.");
}

