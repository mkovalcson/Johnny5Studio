using System.Windows.Media.Media3D;
using System.Xml.Linq;
using N = System.Numerics;

namespace ServoAnimator;

internal sealed partial class UrdfScene
{
    private FlexibleBellows _flexibleBellows;
    private N.Matrix4x4[] _bellowsRings;
    private BellowsSurface[] _bellowsSurfaces;
    private double _bellowsPitch = double.NaN;
    private N.Matrix4x4 _bellowsLowerFrame = N.Matrix4x4.Identity;

    private sealed class BellowsSurface(GeometryModel3D model)
    {
        public readonly GeometryModel3D Model = model;
        public MeshGeometry3D Source, Output;
        public int[] Rings;
    }

    private void InitializeFlexibleBellows(XElement robot)
    {
        _flexibleBellows = FlexibleBellows.Read(robot);
        if (_flexibleBellows == null || !_visuals.TryGetValue(_flexibleBellows.Visual, out var visual)) return;
        _bellowsSurfaces = _openBackVisuals.TryGetValue(visual, out var back)
            ? [new(visual), new(back)] : [new(visual)];
        _bellowsRings = new N.Matrix4x4[_flexibleBellows.RingCount];
        UpdateFlexibleBellows();
    }

    private void UpdateFlexibleBellows(string changedJoint = null)
    {
        if (_bellowsSurfaces == null || (changedJoint != null && !_flexibleBellows.Affects(changedJoint))) return;
        double pitch = _joints[_flexibleBellows.DriveJoint].Position;
        var lowerFrame = _bellowsLowerFrame;
        if (!FallApartActive && _flexibleBellows.LowerLink is { } lower && _links.ContainsKey(lower))
        {
            var flange = TreadLinkWorld(_flexibleBellows.Flange);
            if (flange.HasInverse)
            {
                flange.Invert();
                var anchor = TreadLinkWorld(lower);
                anchor.Append(flange);
                lowerFrame = new((float)anchor.M11, (float)anchor.M12, (float)anchor.M13, 0,
                    (float)anchor.M21, (float)anchor.M22, (float)anchor.M23, 0,
                    (float)anchor.M31, (float)anchor.M32, (float)anchor.M33, 0,
                    (float)anchor.OffsetX, (float)anchor.OffsetY, (float)anchor.OffsetZ, 1);
            }
        }

        if (pitch == _bellowsPitch && lowerFrame == _bellowsLowerFrame &&
            _bellowsSurfaces.All(s => ReferenceEquals(s.Model.Geometry, s.Output))) return;

        _flexibleBellows.Fill((float)pitch, _bellowsRings, lowerFrame);
        foreach (var surface in _bellowsSurfaces)
        {
            if (!ReferenceEquals(surface.Model.Geometry, surface.Output))
            {
                surface.Source = (MeshGeometry3D)surface.Model.Geometry;
                surface.Rings = surface.Source.Positions.Select(p => _flexibleBellows.Ring(new((float)p.X, (float)p.Y, (float)p.Z))).ToArray();
            }

            var source = surface.Source;
            var positions = new Point3DCollection(source.Positions.Count);
            var normals = new Vector3DCollection(source.Normals.Count);
            for (int i = 0; i < source.Positions.Count; i++)
            {
                var p = source.Positions[i];
                var result = N.Vector3.Transform(new((float)p.X, (float)p.Y, (float)p.Z), _bellowsRings[surface.Rings[i]]);
                positions.Add(new(result.X, result.Y, result.Z));
            }
            if (source.Normals.Count == source.Positions.Count)
            {
                for (int i = 0; i < source.Normals.Count; i++)
                {
                    var n = source.Normals[i];
                    var result = N.Vector3.TransformNormal(new((float)n.X, (float)n.Y, (float)n.Z), _bellowsRings[surface.Rings[i]]);
                    normals.Add(new(result.X, result.Y, result.Z));
                }
            }

            var mesh = new MeshGeometry3D
            {
                Positions = positions,
                Normals = normals,
                TriangleIndices = source.TriangleIndices,
                TextureCoordinates = source.TextureCoordinates
            };
            mesh.Freeze();
            surface.Model.Geometry = surface.Output = mesh;
        }

        _bellowsPitch = pitch;
        _bellowsLowerFrame = lowerFrame;
    }
}

