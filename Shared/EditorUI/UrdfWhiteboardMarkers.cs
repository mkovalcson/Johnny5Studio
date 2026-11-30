#nullable disable
using Color=System.Windows.Media.Color;
using Brush=System.Windows.Media.Brush;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using System.Xml.Linq;

namespace ServoAnimator;

/// <summary>A marker prop, from the &lt;marker nib="x y z" radius="r" default_color="#RRGGBB"/&gt; element of its URDF:
/// the nib tip in model coordinates, the barrel radius, and the colour used when a placement sets none.</summary>
internal sealed record UrdfMarkerSpec(Point3D Nib, double Radius, Color DefaultColor);

/// <summary>A board face that markers stick to and write on, in room coordinates (a link with &lt;writing_surface/&gt;).</summary>
internal sealed record UrdfWritingSurface(string Key, Point3D Center, Vector3D Normal, Vector3D Right, Vector3D Up, double Width, double Height)
{
    internal double Distance(Point3D p) => Vector3D.DotProduct(p - Center, Normal);
    internal bool Inside(Point3D p, double margin = 0) =>
        Math.Abs(Vector3D.DotProduct(p - Center, Right)) <= Width / 2 + margin && Math.Abs(Vector3D.DotProduct(p - Center, Up)) <= Height / 2 + margin;
}

/// <summary>One continuous line of ink on a writing surface. <see cref="Id"/> stays the same while the line grows.</summary>
internal sealed record UrdfInkStroke(Color Color, Vector3D Normal, IReadOnlyList<Point3D> Points)
{
    internal long Id { get; init; }
}

internal static partial class UrdfWhiteboardMarkers
{
    /// <summary>Marker parts with this exact URDF colour (material marker_ink, rgba 1 0 1 1) take the marker's colour.</summary>
    internal static readonly Color InkSentinel = Color.FromRgb(255, 0, 255);
    internal const double StickDistance = .08, ContactDistance = .0035, PressDepth = .04, InkWidth = .0045;

    // Ink sampling asks about every prop many times a frame, so the file's date is checked at most once a second.
    private sealed record Info(DateTime Stamp, UrdfMarkerSpec Marker, string[] Surfaces) { internal long Checked; }
    private static readonly Dictionary<string, Info> Cache = new(StringComparer.OrdinalIgnoreCase);
    private static Info Read(string urdf)
    {
        lock (Cache)
        {
            long now = Stopwatch.GetTimestamp();
            if (Cache.TryGetValue(urdf, out var known) && now - known.Checked < Stopwatch.Frequency) return known;
            var stamp = File.Exists(urdf) ? File.GetLastWriteTimeUtc(urdf) : DateTime.MinValue;
            if (known != null && known.Stamp == stamp) { known.Checked = now; return known; }
            UrdfMarkerSpec marker = null; string[] surfaces = Array.Empty<string>();
            if (stamp != DateTime.MinValue) try
            {
                var root = XDocument.Load(urdf).Root;
                if (root?.Element("marker") is { } m)
                {
                    var nib = ((string)m.Attribute("nib") ?? "0 0 0").Split(' ', StringSplitOptions.RemoveEmptyEntries)
                        .Select(v => double.Parse(v, CultureInfo.InvariantCulture)).ToArray();
                    double radius = double.TryParse((string)m.Attribute("radius"), NumberStyles.Float, CultureInfo.InvariantCulture, out var r) && r > 0 ? r : .0095;
                    marker = new(nib.Length == 3 ? new Point3D(nib[0], nib[1], nib[2]) : new Point3D(), radius,
                        TryColor((string)m.Attribute("default_color"), out var c) ? c : Color.FromRgb(30, 80, 200));
                }
                surfaces = root?.Elements("link").Where(l => l.Element("writing_surface") != null).Select(l => (string)l.Attribute("name")).ToArray() ?? Array.Empty<string>();
            }
            catch (Exception ex) when (ex is IOException or System.Xml.XmlException or FormatException) { }
            return Cache[urdf] = new(stamp, marker, surfaces) { Checked = now };
        }
    }
    internal static UrdfMarkerSpec Marker(string urdf) => urdf != null ? Read(urdf).Marker : null;
    internal static IReadOnlyList<string> SurfaceLinks(string urdf) => urdf != null ? Read(urdf).Surfaces : Array.Empty<string>();

    internal static bool TryColor(string text, out Color color)
    {
        color = default;
        string hex = (text ?? "").Trim().TrimStart('#');
        if (hex.Length != 6 || !int.TryParse(hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out int rgb)) return false;
        color = Color.FromRgb((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb); return true;
    }
    internal static Color ColorFor(UrdfPropPlacement placement, UrdfMarkerSpec spec) =>
        TryColor(placement?.Color, out var c) ? c : spec?.DefaultColor ?? InkSentinel;

    /// <summary>Repaint the reserved marker_ink parts of an unfrozen model copy with <paramref name="color"/>.</summary>
    internal static void Paint(Model3D model, Color color)
    {
        switch (model)
        {
            case Model3DGroup group: foreach (var child in group.Children) Paint(child, color); break;
            case GeometryModel3D geometry:
                if (Repaint(geometry.Material, color) is { } front) geometry.Material = front;
                if (Repaint(geometry.BackMaterial, color) is { } back) geometry.BackMaterial = back;
                break;
        }
    }
    private static Material Repaint(Material material, Color color)
    {
        static bool Reserved(Brush b) => b is SolidColorBrush s && Math.Abs(s.Color.R - 255) <= 2 && s.Color.G <= 2 && Math.Abs(s.Color.B - 255) <= 2;
        switch (material)
        {
            case DiffuseMaterial d when Reserved(d.Brush): return new DiffuseMaterial(Frozen(color)) { AmbientColor = d.AmbientColor };
            case SpecularMaterial s when Reserved(s.Brush): return new SpecularMaterial(Frozen(Color.FromRgb(90, 90, 90)), s.SpecularPower);
            case EmissiveMaterial e when Reserved(e.Brush): return new EmissiveMaterial(Frozen(Colors.Black));
            case MaterialGroup g:
                var parts = g.Children.Select(c => Repaint(c, color)).ToArray();
                if (parts.All(p => p == null)) return null;
                var result = new MaterialGroup();
                for (int i = 0; i < parts.Length; i++) result.Children.Add(parts[i] ?? g.Children[i]);
                return result;
            default: return null;
        }
    }
    private static SolidColorBrush Frozen(Color color) { var b = new SolidColorBrush(color); b.Freeze(); return b; }

    /// <summary>Magnet: a marker left within <see cref="StickDistance"/> of a writing surface lies flat on it, magnet side
    /// down, keeping where it is on the board and its angle in the board's plane.</summary>
    internal static Matrix3D Stick(Matrix3D transform, UrdfMarkerSpec spec, IEnumerable<UrdfWritingSurface> surfaces)
    {
        if (spec == null) return transform;
        double scale = new Vector3D(transform.M11, transform.M12, transform.M13).Length;
        var centre = transform.Transform(new Point3D(spec.Nib.X, spec.Nib.Y, spec.Nib.Z + .06));
        var surface = surfaces.Where(s => Math.Abs(s.Distance(centre)) <= StickDistance && s.Inside(centre, .05))
            .OrderBy(s => Math.Abs(s.Distance(centre))).FirstOrDefault();
        if (surface == null) return transform;
        var axis = transform.Transform(new Vector3D(0, 0, 1));
        axis -= surface.Normal * Vector3D.DotProduct(axis, surface.Normal);
        if (axis.Length < 1e-6) axis = surface.Right;
        axis.Normalize();
        var x = surface.Normal; var y = Vector3D.CrossProduct(axis, x);   // X out of the board: the -X magnet side touches it
        var stuck = new Matrix3D(x.X * scale, x.Y * scale, x.Z * scale, 0, y.X * scale, y.Y * scale, y.Z * scale, 0, axis.X * scale, axis.Y * scale, axis.Z * scale, 0, 0, 0, 0, 1);
        var nib = transform.Transform(spec.Nib);
        var onBoard = nib - surface.Normal * surface.Distance(nib) + surface.Normal * spec.Radius * scale;
        var offset = onBoard - stuck.Transform(spec.Nib);
        stuck.OffsetX = offset.X; stuck.OffsetY = offset.Y; stuck.OffsetZ = offset.Z;
        return stuck;
    }
}

/// <summary>Ink is worked out from the timeline: the held markers' nibs are sampled from the start, and wherever a nib
/// touches a writing surface it leaves a line. Samples are kept with their times, so seeking backward hides later ink
/// and seeking forward extends the record a little at a time.</summary>
internal sealed class UrdfInkRecorder
{
    internal const double SampleRate = 30;
    internal UrdfInkRecorder(double startSeconds=0) { next=Math.Max(0,startSeconds); }
    private readonly List<(double Time, string Marker, Color Color, string Surface, Vector3D Normal, Point3D? Point)> samples = new();
    private readonly List<(double Time, string Marker, Color Color, string Surface, Vector3D Normal, Point3D? Point)> liveSamples = new();
    private double next;
    internal double LiveSampledTo { get; private set; }
    private void Record(double time, IEnumerable<(string Id, Point3D Nib, Color Color, IReadOnlyList<UrdfWritingSurface> Surfaces)> markers, bool live)
    {
        foreach(var marker in markers)
        {
            UrdfWritingSurface touched=null; double depth=0;
            foreach(var surface in marker.Surfaces)
            {
                double d=surface.Distance(marker.Nib);
                if(d<=UrdfWhiteboardMarkers.ContactDistance&&d>=-UrdfWhiteboardMarkers.PressDepth&&surface.Inside(marker.Nib)&&(touched==null||Math.Abs(d)<Math.Abs(depth)))
                { touched=surface;depth=d; }
            }
            var item=(time,marker.Id,marker.Color,touched?.Key,touched?.Normal??default,touched==null?(Point3D?)null:marker.Nib-touched.Normal*depth);
            if(live)liveSamples.Add(item);else samples.Add(item);
        }
    }
    // Fresh contact is visible immediately; historical catch-up must not delay the moving nib.
    internal void ObserveLive(double time, IEnumerable<(string Id, Point3D Nib, Color Color, IReadOnlyList<UrdfWritingSurface> Surfaces)> markers)
    {
        if(time<next-1e-9)return;
        Record(time,markers,true);LiveSampledTo=Math.Max(LiveSampledTo,time);
    }
    internal double SampledTo => next;

    /// <summary>Sample up to <paramref name="time"/>, for at most <paramref name="budgetMs"/>. <paramref name="sample"/>
    /// returns each visible marker's nib, colour and the surfaces at a timeline instant.</summary>
    internal bool Extend(double time, Func<double, IEnumerable<(string Id, Point3D Nib, Color Color, IReadOnlyList<UrdfWritingSurface> Surfaces)>> sample, double budgetMs)
    {
        var clock = Stopwatch.StartNew();
        while (next <= time + 1e-9)
        {
            if (clock.Elapsed.TotalMilliseconds > budgetMs) return false;
            Record(next,sample(next),false);
            next += 1 / SampleRate;
            liveSamples.RemoveAll(sample=>sample.Time<next-1e-9);
        }
        return true;
    }

    // One marker's lines, built sample by sample. Finished strokes never change; the open line grows.
    private sealed class Pen
    {
        internal readonly List<UrdfInkStroke> Done = new();
        private List<Point3D> line; private long lineId; private string surface; private Color color; private Vector3D normal;
        private double lastTime = double.NegativeInfinity;
        private UrdfInkStroke open; // the open line as last handed out, reused while it has not grown
        internal Pen Copy() => new() { line = line == null ? null : new(line), lineId = lineId, surface = surface, color = color, normal = normal, lastTime = lastTime };
        internal void Add((double Time, string Marker, Color Color, string Surface, Vector3D Normal, Point3D? Point) s, List<UrdfInkStroke> done, Func<long> id)
        {
            if (s.Point == null || s.Surface != surface || s.Color != color || s.Time - lastTime > 2.5 / SampleRate) Flush(done);
            lastTime = s.Time;
            if (s.Point == null) { surface = null; return; }
            if (line == null) { line = new(); lineId = id(); surface = s.Surface; color = s.Color; normal = s.Normal; }
            if (line.Count == 0 || (line[^1] - s.Point.Value).Length > .0005) line.Add(s.Point.Value);
        }
        private void Flush(List<UrdfInkStroke> done) { if (line != null && line.Count > 0) done.Add(new(color, normal, line) { Id = lineId }); line = null; open = null; }
        internal UrdfInkStroke Open
        {
            get
            {
                if (line == null || line.Count == 0) return null;
                if (open == null || open.Id != lineId || open.Points.Count != line.Count) open = new(color, normal, line.ToArray()) { Id = lineId };
                return open;
            }
        }
    }
    private readonly Dictionary<string, Pen> pens = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<string> penOrder = new();
    private int consumed;
    private double consumedTime = double.NegativeInfinity;
    private long strokeIds;
    /// <summary>How many times the strokes were worked out again from the first sample (each seek backward).</summary>
    internal int StrokeRestarts { get; private set; }
    private Pen PenFor(string marker)
    {
        if (!pens.TryGetValue(marker, out var pen)) { pens[marker] = pen = new(); penOrder.Add(marker); }
        return pen;
    }

    /// <summary>The ink written by <paramref name="time"/>, one list per marker in the order the markers appear. Moving
    /// forward only adds the new samples to the strokes already built; moving backward starts them over. Each stroke
    /// keeps its <see cref="UrdfInkStroke.Id"/> while it grows, so the ink mesh can add just the new part.</summary>
    internal IReadOnlyList<UrdfInkStroke> Strokes(double time)
    {
        if (time < consumedTime - 1e-9)
        { pens.Clear(); penOrder.Clear(); consumed = 0; consumedTime = double.NegativeInfinity; StrokeRestarts++; }
        for (; consumed < samples.Count && samples[consumed].Time <= time + 1e-9; consumed++)
        {
            var s = samples[consumed]; consumedTime = s.Time;
            var pen = PenFor(s.Marker); pen.Add(s, pen.Done, () => ++strokeIds);
        }
        // Live samples past the record continue copies of the pens: catch-up replaces them with timeline samples.
        Dictionary<string, (Pen Pen, List<UrdfInkStroke> Done)> live = null; List<string> liveOnly = null;
        foreach (var s in liveSamples)
        {
            if (s.Time < next - 1e-9 || s.Time > time + 1e-9) continue;
            live ??= new(StringComparer.OrdinalIgnoreCase);
            if (!live.TryGetValue(s.Marker, out var copy))
            {
                bool known = pens.TryGetValue(s.Marker, out var pen);
                live[s.Marker] = copy = (known ? pen.Copy() : new(), new());
                if (!known) (liveOnly ??= new()).Add(s.Marker);
            }
            // Negative ids, the same each time for the same live sample, so live ink is not rebuilt every frame.
            long liveId = -(1 + (long)Math.Round(s.Time * 1000) * 64 + (StringComparer.OrdinalIgnoreCase.GetHashCode(s.Marker) & 63));
            copy.Pen.Add(s, copy.Done, () => liveId);
        }
        var result = new List<UrdfInkStroke>();
        void Emit(string marker, Pen pen)
        {
            result.AddRange(pen.Done);
            if (live != null && live.TryGetValue(marker, out var copy)) { result.AddRange(copy.Done); pen = copy.Pen; }
            if (pen.Open is { } open) result.Add(open);
        }
        foreach (var marker in penOrder) Emit(marker, pens[marker]);
        foreach (var marker in liveOnly ?? new()) Emit(marker, new());
        return result;
    }
}

/// <summary>The ink layer: flat ribbons just proud of the board. Each colour's ribbons are split into meshes of at most
/// <see cref="ChunkQuads"/> quads and only the newest mesh is rebuilt as ink is added, so a frame's cost does not grow
/// with how much is already written. Single-point strokes (taps) are square dots kept in their own small mesh, because
/// a dot is replaced by a line once the pen moves. A stroke that shrinks, changes or disappears (a seek backward)
/// rebuilds the layer.</summary>
internal sealed class UrdfInkMesh
{
    internal const int ChunkQuads = 256;
    private sealed class Chunk
    {
        internal readonly GeometryModel3D Model; internal readonly List<Point3D> Positions = new(); internal bool Dirty;
        internal Chunk(Material material) { Model = new GeometryModel3D { Material = material, BackMaterial = material }; }
    }
    private sealed class Layer
    {
        internal Material Material; internal Chunk Open;
        internal Chunk Dots; internal readonly Dictionary<long, Point3D[]> DotQuads = new(); internal bool DotsChanged;
    }
    private readonly Dictionary<Color, Layer> layers = new();
    private readonly Dictionary<long, (int Count, Point3D Last, Color Color)> built = new();
    internal Model3DGroup Root { get; } = new();
    /// <summary>Times the whole layer was built again.</summary>
    internal int Rebuilds { get; private set; }
    /// <summary>Meshes made so far; adding ink to a full board makes one, not one per chunk.</summary>
    internal int MeshUpdates { get; private set; }
    internal int QuadCount { get; private set; }

    internal void Update(IReadOnlyList<UrdfInkStroke> strokes)
    {
        int known = 0; bool grows = true;
        foreach (var s in strokes)
            if (built.TryGetValue(s.Id, out var b))
            {
                known++;
                if (s.Points.Count < b.Count || s.Color != b.Color || s.Points[b.Count - 1] != b.Last) { grows = false; break; }
            }
        if (!grows || known != built.Count)
        {
            Root.Children.Clear(); layers.Clear(); built.Clear(); QuadCount = 0; Rebuilds++;
        }
        foreach (var s in strokes)
        {
            int from = built.TryGetValue(s.Id, out var b) ? b.Count : 0;
            if (from >= s.Points.Count) continue;
            Append(s, from);
            built[s.Id] = (s.Points.Count, s.Points[^1], s.Color);
        }
        foreach (var layer in layers.Values)
        {
            if (layer.Open?.Dirty == true) Publish(layer.Open);
            if (layer.DotsChanged) PublishDots(layer);
        }
    }
    private void PublishDots(Layer layer)
    {
        layer.DotsChanged = false;
        if (layer.DotQuads.Count == 0)
        {
            if (layer.Dots != null) Root.Children.Remove(layer.Dots.Model);
            layer.Dots = null; return;
        }
        if (layer.Dots == null) { layer.Dots = new Chunk(layer.Material); Root.Children.Add(layer.Dots.Model); }
        layer.Dots.Positions.Clear();
        foreach (var quad in layer.DotQuads.Values) layer.Dots.Positions.AddRange(quad);
        Publish(layer.Dots);
    }

    private void Append(UrdfInkStroke stroke, int from)
    {
        if (!layers.TryGetValue(stroke.Color, out var layer)) layers[stroke.Color] = layer = new() { Material = Material(stroke.Color) };
        var lift = stroke.Normal * .0012; double half = UrdfWhiteboardMarkers.InkWidth / 2;
        var points = stroke.Points;
        if (points.Count == 1)
        {
            var any = Math.Abs(stroke.Normal.Z) < .9 ? new Vector3D(0, 0, 1) : new Vector3D(1, 0, 0);
            var u = Vector3D.CrossProduct(stroke.Normal, any); u.Normalize(); var v = Vector3D.CrossProduct(stroke.Normal, u);
            layer.DotQuads[stroke.Id] = new[] { points[0] - u * half - v * half + lift, points[0] + u * half - v * half + lift, points[0] + u * half + v * half + lift, points[0] - u * half + v * half + lift };
            layer.DotsChanged = true; QuadCount++;
            return;
        }
        if (from == 1 && layer.DotQuads.Remove(stroke.Id)) { layer.DotsChanged = true; QuadCount--; }
        // The segment ending at the last point already drawn is drawn; carry on from there.
        for (int i = Math.Max(0, from - 1); i + 1 < points.Count; i++)
        {
            var along = points[i + 1] - points[i]; if (along.Length < 1e-9) continue; along.Normalize();
            var side = Vector3D.CrossProduct(stroke.Normal, along); side.Normalize(); side *= half;
            // Extend each segment by half a width so joints and ends are round enough at marker scale.
            var a = points[i] - along * half; var b = points[i + 1] + along * half;
            Quad(layer, a - side + lift, b - side + lift, b + side + lift, a + side + lift);
        }
    }
    private void Quad(Layer layer, Point3D a, Point3D b, Point3D c, Point3D d)
    {
        if (layer.Open == null || layer.Open.Positions.Count >= ChunkQuads * 4)
        {
            if (layer.Open?.Dirty == true) Publish(layer.Open);
            layer.Open = new Chunk(layer.Material); Root.Children.Add(layer.Open.Model);
        }
        layer.Open.Positions.Add(a); layer.Open.Positions.Add(b); layer.Open.Positions.Add(c); layer.Open.Positions.Add(d);
        layer.Open.Dirty = true; QuadCount++;
    }
    private void Publish(Chunk chunk)
    {
        int quads = chunk.Positions.Count / 4;
        var indices = new Int32Collection(quads * 6);
        for (int q = 0; q < quads; q++) foreach (int k in QuadIndices) indices.Add(q * 4 + k);
        var mesh = new MeshGeometry3D { Positions = new Point3DCollection(chunk.Positions), TriangleIndices = indices };
        mesh.Freeze();
        chunk.Model.Geometry = mesh; chunk.Dirty = false; MeshUpdates++;
    }
    private static readonly int[] QuadIndices = { 0, 1, 2, 0, 2, 3 };
    private static Material Material(Color color)
    {
        var material = new MaterialGroup();
        material.Children.Add(new DiffuseMaterial(new SolidColorBrush(color)));
        material.Children.Add(new EmissiveMaterial(new SolidColorBrush(Color.FromRgb((byte)(color.R / 4), (byte)(color.G / 4), (byte)(color.B / 4)))));
        material.Freeze();
        return material;
    }
}
