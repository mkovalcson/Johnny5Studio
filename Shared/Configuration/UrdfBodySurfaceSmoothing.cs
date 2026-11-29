using System.IO;

namespace ServoAnimator;

public static class UrdfBodySurfaceSmoothing
{
    // STL exports supply discrete facet normals. Other mesh formats can carry
    // authored corner normals, and the generated primitives have their own normals.
    public static bool Includes(string source) =>
        string.Equals(Path.GetExtension(source), ".stl", StringComparison.OrdinalIgnoreCase);
}
