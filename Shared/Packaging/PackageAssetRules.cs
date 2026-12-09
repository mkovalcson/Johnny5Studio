using System.Xml.Linq;

namespace ServoAnimator;

internal sealed record PackageAssetRules(
    Func<string, string, XDocument, string> PackageTarget,
    string FallApartPath,
    Func<string, IReadOnlyCollection<string>> FallApartLinks,
    Func<string, bool> HasExteriorMeshes,
    string BeamDefaultSound,
    string BeamNoSound,
    string FireLaserDefaultSound,
    string FireLaserNoSound,
    IReadOnlyDictionary<string, string> FireLaserBuiltInSounds);
