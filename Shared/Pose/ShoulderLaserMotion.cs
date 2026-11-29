using System.Xml.Linq;

namespace ServoAnimator;

/// <summary>Coordinates the visual shoulder accessory with the chest and its sliding support.</summary>
public sealed class ShoulderLaserMotion
{
    public string ChestJoint { get; }
    public string RequestJoint { get; }
    public string HingeJoint { get; }
    public string SlideJoint { get; }
    public double ChestStop { get; }

    private readonly double _highestChest;
    private readonly double _requestMaximum;
    private readonly double _stowedPitch;
    private readonly double[] _retractionMetres;
    private bool _blocked;
    private const double Tolerance = 1e-8;

    private ShoulderLaserMotion(string chest, string request, string hinge, string slide,
        double highestChest, double chestStop, double requestMaximum, double stowedPitch, double[] retractionMetres)
    {
        ChestJoint = chest;
        RequestJoint = request;
        HingeJoint = hinge;
        SlideJoint = slide;
        _highestChest = highestChest;
        ChestStop = chestStop;
        _requestMaximum = requestMaximum;
        _stowedPitch = stowedPitch;
        _retractionMetres = retractionMetres;
    }

    public static ShoulderLaserMotion Read(XElement robot)
    {
        var model = robot.Element("johnny5_shoulder_laser");
        if ((string)model?.Attribute("version") != "1")
            return null;
        var chest = (string)model.Attribute("chestJoint");
        var request = (string)model.Attribute("requestJoint");
        var hinge = (string)model.Attribute("hingeJoint");
        var slide = (string)model.Attribute("slideJoint");
        var joints = robot.Elements("joint").ToDictionary(j => (string)j.Attribute("name"), StringComparer.Ordinal);
        foreach (var name in new[] { chest, request, hinge, slide })
            if (string.IsNullOrEmpty(name) || !joints.ContainsKey(name))
                return null;
        var high = (double?)model.Attribute("highestChest");
        var stop = (double?)joints[chest].Element("limit")?.Attribute("upper");
        var max = (double?)joints[request].Element("limit")?.Attribute("upper");
        var slideLimit = (double?)joints[slide].Element("limit")?.Attribute("lower");
        var slideUpper = (double?)joints[slide].Element("limit")?.Attribute("upper");
        var pitch = (double?)model.Attribute("stowedPitch");
        var profile = model.Elements("sample").Select(s => (double?)s.Attribute("retraction") ?? double.NaN).ToArray();
        if (high is not double min || stop is not double limit || max is not double requestMaximum
            || pitch is not double stowedPitch || slideLimit is not double minSlide || slideUpper is not double maxSlide
            || !double.IsFinite(minSlide) || !double.IsFinite(maxSlide) || minSlide > 0 || maxSlide < 0
            || !double.IsFinite(min) || !double.IsFinite(limit) || !double.IsFinite(stowedPitch)
            || !double.IsFinite(requestMaximum) || requestMaximum <= 0 || limit <= min
            || profile.Length < 2
            || profile.Any(p => !double.IsFinite(p) || -p < minSlide - Tolerance || -p > maxSlide + Tolerance)
            || profile.Zip(profile.Skip(1)).Any(p => p.First > p.Second))
            return null;
        return new(chest, request, hinge, slide, min, limit, requestMaximum, stowedPitch, profile);
    }

    public bool Handles(string name) => name == ChestJoint || name == RequestJoint;

    public (double Hinge, double Slide) Resolve(double chest, double request)
    {
        if (request <= Tolerance)
        {
            _blocked = false;
            return (0, 0);
        }

        if (chest < _highestChest - Tolerance)
            _blocked = true;
        if (_blocked)
            return (0, 0);

        var amount = Math.Clamp(request / _requestMaximum, 0, 1);
        var station = Math.Clamp((chest - _highestChest) / (ChestStop - _highestChest), 0, 1)
            * (_retractionMetres.Length - 1);
        var index = Math.Min((int)station, _retractionMetres.Length - 2);
        var retraction = _retractionMetres[index]
            + (station - index) * (_retractionMetres[index + 1] - _retractionMetres[index]);
        return (amount * -(_stowedPitch + chest), -amount * retraction);
    }
}

