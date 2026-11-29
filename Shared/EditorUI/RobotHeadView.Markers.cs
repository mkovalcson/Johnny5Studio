using System.Windows.Media;
using System.Windows.Media.Media3D;

namespace ServoAnimator;

// Whiteboard markers: magnetic sticking to writing surfaces, nib positions for ink, and the ink layer.
public sealed partial class RobotHeadView
{
    private static readonly Dictionary<string, UrdfScene> MarkerSurfaceScenes = new(StringComparer.OrdinalIgnoreCase);
    private static UrdfScene SurfaceScene(string urdf)
    {
        lock (MarkerSurfaceScenes)
        {
            if (!MarkerSurfaceScenes.TryGetValue(urdf, out var scene))
            {
                try { scene = UrdfScene.Load(urdf, optimizeExterior: false); }
                catch (Exception ex) when (ex is System.IO.IOException or System.Xml.XmlException or System.IO.InvalidDataException) { scene = null; }
                MarkerSurfaceScenes[urdf] = scene;
            }
            return scene;
        }
    }
    private Model3DGroup _inkLayer;
    private string _inkSignature = "";

    /// <summary>Writing surfaces in room coordinates: Scene Setup props, then the given timeline props.</summary>
    internal IReadOnlyList<UrdfWritingSurface> WritingSurfaces(IEnumerable<(UrdfPropPlacement Placement, Matrix3D Transform)> timelineProps)
    {
        var result = new List<UrdfWritingSurface>();
        int index = 0;
        foreach (var prop in _stage?.Props ?? new())
        {
            index++;
            string file;
            try { file = prop.Resolve(PropRoot); } catch (Exception ex) when (ex is System.IO.IOException or System.IO.InvalidDataException) { continue; }
            if (UrdfWhiteboardMarkers.SurfaceLinks(file).Count == 0) continue;
            result.AddRange(UrdfWhiteboardMarkers.Surfaces("scene" + index, file, PropPlacement(prop), SurfaceScene));
        }
        index = 0;
        foreach (var (placement, transform) in timelineProps ?? Array.Empty<(UrdfPropPlacement, Matrix3D)>())
        {
            index++;
            string file;
            try { file = placement.Resolve(PropRoot); } catch (Exception ex) when (ex is System.IO.IOException or System.IO.InvalidDataException) { continue; }
            if (UrdfWhiteboardMarkers.SurfaceLinks(file).Count == 0) continue;
            result.AddRange(UrdfWhiteboardMarkers.Surfaces("prop" + index + ":" + placement.ModelFile, file, transform, SurfaceScene));
        }
        return result;
    }

    /// <summary>The prop timeline's magnet: markers placed or released near a writing surface stick to it.</summary>
    internal Matrix3D PropMagnet(UrdfPropPlacement placement, Matrix3D local, IEnumerable<(UrdfPropPlacement Placement, Matrix3D Transform)> others)
    {
        string file;
        try { file = placement.Resolve(PropRoot); } catch (Exception ex) when (ex is System.IO.IOException or System.IO.InvalidDataException) { return local; }
        var marker = UrdfWhiteboardMarkers.Marker(file);
        return marker == null ? local : UrdfWhiteboardMarkers.Stick(local, marker, WritingSurfaces(others));
    }

    /// <summary>Each visible marker's nib and colour, with the writing surfaces around it, for ink sampling.</summary>
    internal IEnumerable<(string Id, Point3D Nib, Color Color, IReadOnlyList<UrdfWritingSurface> Surfaces)> MarkerNibs(IReadOnlyList<UrdfPropFrame> frames)
    {
        var markers = new List<(UrdfPropFrame Frame, UrdfMarkerSpec Spec)>();
        foreach (var frame in frames)
        {
            try { if (UrdfWhiteboardMarkers.Marker(frame.Placement.Resolve(PropRoot)) is { } spec) markers.Add((frame, spec)); }
            catch (Exception ex) when (ex is System.IO.IOException or System.IO.InvalidDataException) { }
        }
        if (markers.Count == 0) return Array.Empty<(string, Point3D, Color, IReadOnlyList<UrdfWritingSurface>)>();
        var surfaces = WritingSurfaces(frames.Select(f => (f.Placement, f.Transform)));
        return markers.Select(m => (m.Frame.Id, m.Frame.Transform.Transform(m.Spec.Nib), UrdfWhiteboardMarkers.ColorFor(m.Frame.Placement, m.Spec), surfaces));
    }

    /// <summary>Show the ink written so far (room coordinates), rebuilding only when it changes.</summary>
    internal void ApplyInk(IReadOnlyList<UrdfInkStroke> strokes)
    {
        if (_sceneLightingRoot == null) return;
        string signature = strokes.Count == 0 ? "" : strokes.Count + ":" + strokes.Sum(s => s.Points.Count) + ":" + string.Join(",", strokes.Select(s => s.Color.ToString() + s.Points[^1]));
        if (signature.Length == 0)
        {
            if (_inkLayer != null) _sceneLightingRoot.Children.Remove(_inkLayer);
            _inkLayer = null; _inkSignature = ""; return;
        }
        if (signature != _inkSignature || _inkLayer == null)
        {
            if(_inkLayer==null)
            {
                _inkLayer=new();
                _sceneLightingRoot.Children.Add(_inkLayer);
            }
            var ink=UrdfInkRecorder.Build(strokes);
            _inkLayer.Children.Clear();
            foreach(var child in ink.Children)_inkLayer.Children.Add(child);
            _inkSignature=signature;
        }
        var room = PropRoomTransform();
        if (_inkLayer.Transform?.Value != room) _inkLayer.Transform = new MatrixTransform3D(room);
    }
}
