using System.Windows.Media.Media3D;
namespace ServoAnimator;
internal static partial class UrdfWhiteboardMarkers
{
    // Each writing surface's box corners in the prop's own coordinates, worked out once per version of the file.
    private static readonly Dictionary<string, (Info Source, (string Link, Point3D[] Corners)[] Boxes)> SurfaceBoxes = new(StringComparer.OrdinalIgnoreCase);
    private static (string Link, Point3D[] Corners)[] LocalSurfaces(string urdf, Func<string, UrdfScene> load)
    {
        var info = Read(urdf);
        lock (SurfaceBoxes)
            if (SurfaceBoxes.TryGetValue(urdf, out var known) && ReferenceEquals(known.Source, info)) return known.Boxes;
        var scene = load(urdf);
        var boxes = info.Surfaces.Select(link => (link, scene?.GetWorldVisualBoundsPoints(new[] { link })))
            .Where(b => b.Item2 != null && b.Item2.Count >= 8).Select(b => (b.link, b.Item2.Take(8).ToArray())).ToArray();
        lock (SurfaceBoxes) SurfaceBoxes[urdf] = (info, boxes);
        return boxes;
    }

    /// <summary>The writing surfaces of one placed prop, given its placement in room coordinates.</summary>
    internal static IEnumerable<UrdfWritingSurface> Surfaces(string key, string urdf, Matrix3D placement, Func<string, UrdfScene> load)
    {
        if (SurfaceLinks(urdf).Count == 0) yield break;
        foreach (var (link, corners) in LocalSurfaces(urdf, load))
        {
            var world = corners.Select(placement.Transform).ToArray();
            var screen = TvScreen.FromBoxCorners(world, placement.Transform(new Point3D(100, 0, 0)));
            if (screen != null) yield return new(key + "/" + link, screen.Center, screen.Normal, screen.Right, screen.Up, screen.Width, screen.Height);
        }
    }

}
