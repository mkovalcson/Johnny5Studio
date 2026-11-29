using System.Windows.Media.Media3D;
namespace ServoAnimator;
internal static partial class UrdfWhiteboardMarkers
{
    /// <summary>The writing surfaces of one placed prop, given its placement in room coordinates.</summary>
    internal static IEnumerable<UrdfWritingSurface> Surfaces(string key, string urdf, Matrix3D placement, Func<string, UrdfScene> load)
    {
        var links = SurfaceLinks(urdf);
        if (links.Count == 0) yield break;
        var scene = load(urdf);
        foreach (var link in links)
        {
            var corners = scene?.GetWorldVisualBoundsPoints(new[] { link });
            if (corners == null || corners.Count < 8) continue;
            var world = corners.Take(8).Select(placement.Transform).ToArray();
            var screen = TvScreen.FromBoxCorners(world, placement.Transform(new Point3D(100, 0, 0)));
            if (screen != null) yield return new(key + "/" + link, screen.Center, screen.Normal, screen.Right, screen.Up, screen.Width, screen.Height);
        }
    }

}
