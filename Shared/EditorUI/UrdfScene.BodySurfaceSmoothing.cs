using System.Runtime.CompilerServices;
using System.Windows.Media.Media3D;

namespace ServoAnimator;

internal sealed partial class UrdfScene
{
    private readonly Dictionary<GeometryModel3D, MeshGeometry3D> _curvedBodySurfaces = new();
    private readonly ConditionalWeakTable<MeshGeometry3D, MeshGeometry3D> _smoothedBodyMeshes = new();
    private bool _smoothCurvedBodySurfaces;
    private SurfaceNormalCache _surfaceNormalCache;
    private sealed record SurfaceNormalSource(string Path, string Variant);
    private readonly ConditionalWeakTable<MeshGeometry3D, SurfaceNormalSource> _surfaceNormalSources = new();

    private void TrackSurfaceNormalSource(MeshGeometry3D mesh, string path, string variant) =>
        _surfaceNormalSources.AddOrUpdate(mesh, new(path, variant));

    internal void SetBodySurfaceSmoothing(bool enabled)
    {
        if (_smoothCurvedBodySurfaces == enabled) return;
        _smoothCurvedBodySurfaces = enabled;
        foreach (var surface in _curvedBodySurfaces)
            surface.Key.Geometry = BodySurfaceGeometry(surface.Value);
        RefreshDisplayTreadFrames();
        UpdateFlexibleBellows();
    }

    private MeshGeometry3D BodySurfaceGeometry(MeshGeometry3D original) =>
        _smoothCurvedBodySurfaces
            ? _smoothedBodyMeshes.GetValue(original, PrepareSurfaceNormals)
            : original;

    private MeshGeometry3D PrepareSurfaceNormals(MeshGeometry3D original)
    {
        SurfaceNormalCache.Entry entry = _surfaceNormalSources.TryGetValue(original, out var source)
            ? _surfaceNormalCache?.Open(source.Path, source.Variant, original.Positions.Count)
            : null;
        if (entry != null && entry.TryRead(out var cached))
        {
            if (cached.Length == 0) return original;
            var normals = new System.Windows.Media.Media3D.Vector3DCollection(original.Positions.Count);
            for (int i = 0; i < cached.Length; i += 3)
            {
                var normal = new Vector3D(cached[i], cached[i + 1], cached[i + 2]);
                if (normal.LengthSquared > 0) normal.Normalize();
                normals.Add(normal);
            }
            var mesh = new MeshGeometry3D
            {
                Positions = original.Positions,
                TriangleIndices = original.TriangleIndices,
                TextureCoordinates = original.TextureCoordinates,
                Normals = normals
            };
            mesh.Freeze();
            return mesh;
        }

        var smoothed = PrimitiveMeshes.SmoothSurfaceNormals(original);
        if (entry != null)
        {
            short[] packed = ReferenceEquals(smoothed, original) ? [] : new short[smoothed.Normals.Count * 3];
            for (int i = 0; i < packed.Length; i += 3)
            {
                var normal = smoothed.Normals[i / 3];
                packed[i] = SurfaceNormalCache.Pack(normal.X);
                packed[i + 1] = SurfaceNormalCache.Pack(normal.Y);
                packed[i + 2] = SurfaceNormalCache.Pack(normal.Z);
            }
            entry.Store(packed);
        }
        return smoothed;
    }
}
