using System.Globalization;
using System.Xml.Linq;

namespace ServoAnimator;

/// <summary>A planar pin-to-pin actuator whose barrel pivots about local Y and whose rod slides along local Z.</summary>
public sealed record PlanarActuator(
    string DriveJoint, string PivotJoint, string SlideJoint, string AnchorLink, double RestLength, string? DeploymentJoint = null, string? DeployedAnchorLink = null, bool Rigid = false,
    double? DeployedTravel = null, double SlideAxisX = 0, double SlideAxisZ = 1, double RestPinX = 0, double? RestPinZ = null)
{
    public static IEnumerable<PlanarActuator> ReadAll(XElement robot)
    {
        foreach (var element in robot.Elements())
        {
            if (element.Name != "johnny5_waist_actuator" && element.Name != "johnny5_planar_actuator") continue;
            if (Read(element, robot) is { } actuator) yield return actuator;
        }
    }

    private static PlanarActuator? Read(XElement element, XElement robot)
    {
        if ((string?)element?.Attribute("version") != "1"
            || (string?)element.Attribute("driveJoint") is not { Length: > 0 } drive
            || (string?)element.Attribute("pivotJoint") is not { Length: > 0 } pivot
            || (string?)element.Attribute("slideJoint") is not { Length: > 0 } slide
            || (string?)element.Attribute("anchorLink") is not { Length: > 0 } anchor
            || !double.TryParse((string?)element.Attribute("restLength"), NumberStyles.Float, CultureInfo.InvariantCulture, out double rest)
            || !double.IsFinite(rest) || rest <= 0)
            return null;

        var deployment = (string?)element.Attribute("deploymentJoint");
        var deployedAnchor = (string?)element.Attribute("deployedAnchorLink");
        if (string.IsNullOrWhiteSpace(deployment) != string.IsNullOrWhiteSpace(deployedAnchor))
            return null;

        bool rigid = bool.TryParse((string?)element.Attribute("rigid"), out bool value) && value;
        double? deployedTravel = null;
        double axisX = 0, axisZ = 1, pinX = 0;
        double? pinZ = null;
        if (element.Attribute("deployedTravel") is { } travel)
        {
            if (rigid || !double.TryParse(travel.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out double valueInMetres)
                || !double.IsFinite(valueInMetres) || rest + valueInMetres < .001)
                return null;

            var slider = robot.Elements("joint").FirstOrDefault(j => (string?)j.Attribute("name") == slide);
            var axis = slider?.Element("axis")?.Attribute("xyz")?.Value.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            if (axis?.Length != 3
                || !double.TryParse(axis[0], NumberStyles.Float, CultureInfo.InvariantCulture, out axisX)
                || !double.TryParse(axis[1], NumberStyles.Float, CultureInfo.InvariantCulture, out double axisY)
                || !double.TryParse(axis[2], NumberStyles.Float, CultureInfo.InvariantCulture, out axisZ)
                || !double.IsFinite(axisY) || Math.Abs(axisY) > 1e-9
                || !double.IsFinite(axisX) || !double.IsFinite(axisZ) || Math.Abs(double.Hypot(axisX, axisZ) - 1) > 1e-6)
                return null;
            var neutral = slider?.Element("origin")?.Attribute("xyz")?.Value.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            if (neutral?.Length != 3
                || !double.TryParse(neutral[0], NumberStyles.Float, CultureInfo.InvariantCulture, out pinX)
                || !double.TryParse(neutral[1], NumberStyles.Float, CultureInfo.InvariantCulture, out double pinY)
                || !double.TryParse(neutral[2], NumberStyles.Float, CultureInfo.InvariantCulture, out double z)
                || !double.IsFinite(pinX) || !double.IsFinite(pinY) || !double.IsFinite(z)
                || Math.Abs(pinY) > 1e-9 || Math.Abs(double.Hypot(pinX, z) - rest) > 1e-6)
                return null;
            pinZ = z;
            deployedTravel = valueInMetres;
        }

        if ((rigid || deployedTravel.HasValue) && string.IsNullOrWhiteSpace(deployment))
            return null;
        return new(drive, pivot, slide, anchor, rest, deployment, deployedAnchor, rigid, deployedTravel, axisX, axisZ, pinX, pinZ);
    }

    public bool HasConstrainedSpan => Rigid || DeployedTravel.HasValue;
    public bool HasTransition => !string.IsNullOrWhiteSpace(DeploymentJoint);

    public static double DeploymentWeight(double position, double minimum, double maximum) =>
        maximum > minimum && double.IsFinite(position)
            ? Math.Clamp((position - minimum) / (maximum - minimum), 0, 1)
            : 0;

    private (double X, double Z) PinAt(double travel) =>
        (RestPinX + travel * SlideAxisX, (RestPinZ ?? RestLength) + travel * SlideAxisZ);

    /// <summary>Distance between pins at this deployment fraction, with the slider on its own axis.</summary>
    public double SpanAt(double weight)
    {
        var pin = PinAt(DeployedTravel.GetValueOrDefault() * weight);
        return double.Hypot(pin.X, pin.Z);
    }

    public double ArcScale(double x, double z, double weight = 0)
    {
        double distance = double.Hypot(x, z);
        return distance >= .001 && double.IsFinite(distance) ? SpanAt(weight) / distance : 0;
    }

    public bool TrySolve(double x, double z, out double swivel, out double travel, double weight = 0)
    {
        swivel = 0;
        travel = 0;
        double distance = double.Hypot(x, z);
        if (!double.IsFinite(distance) || distance < .001)
            return false;

        swivel = Math.Atan2(x, z);
        if (HasConstrainedSpan)
        {
            travel = DeployedTravel.GetValueOrDefault() * weight;
            var pin = PinAt(travel);
            swivel -= Math.Atan2(pin.X, pin.Z);
        }
        else
            travel = distance - RestLength;
        return true;
    }
}
