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

/// <summary>One continuous line of ink on a writing surface.</summary>
internal sealed record UrdfInkStroke(Color Color, Vector3D Normal, IReadOnlyList<Point3D> Points);

internal static partial class UrdfWhiteboardMarkers
{
    /// <summary>Marker parts with this exact URDF colour (material marker_ink, rgba 1 0 1 1) take the marker's colour.</summary>
    internal static readonly Color InkSentinel = Color.FromRgb(255, 0, 255);
    internal const double StickDistance = .08, ContactDistance = .0035, PressDepth = .04, InkWidth = .0045;

    private sealed record Info(DateTime Stamp, UrdfMarkerSpec Marker, string[] Surfaces);
    private static readonly Dictionary<string, Info> Cache = new(StringComparer.OrdinalIgnoreCase);
    private static Info Read(string urdf)
    {
        var stamp = File.GetLastWriteTimeUtc(urdf);
        lock (Cache)
        {
            if (Cache.TryGetValue(urdf, out var known) && known.Stamp == stamp) return known;
            UrdfMarkerSpec marker = null; string[] surfaces = Array.Empty<string>();
            try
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
            return Cache[urdf] = new(stamp, marker, surfaces);
        }
    }
    internal static UrdfMarkerSpec Marker(string urdf) => urdf != null && File.Exists(urdf) ? Read(urdf).Marker : null;
    internal static IReadOnlyList<string> SurfaceLinks(string urdf) => urdf != null && File.Exists(urdf) ? Read(urdf).Surfaces : Array.Empty<string>();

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

    internal IReadOnlyList<UrdfInkStroke> Strokes(double time)
    {
        var strokes = new List<UrdfInkStroke>();
        foreach (var marker in samples.Concat(liveSamples.Where(s=>s.Time>=next-1e-9)).Where(s => s.Time <= time + 1e-9).GroupBy(s => s.Marker, StringComparer.OrdinalIgnoreCase))
        {
            List<Point3D> line = null; string surface = null; Color color = default; Vector3D normal = default;
            void Flush() { if (line != null && line.Count > 0) strokes.Add(new(color, normal, line)); line = null; }
            double lastTime=double.NegativeInfinity;
            foreach (var s in marker.OrderBy(s => s.Time))
            {
                if (s.Point == null || s.Surface != surface || s.Color != color || s.Time-lastTime>2.5/SampleRate) Flush();
                lastTime=s.Time;
                if (s.Point == null) { surface = null; continue; }
                if (line == null) { line = new(); surface = s.Surface; color = s.Color; normal = s.Normal; }
                if (line.Count == 0 || (line[^1] - s.Point.Value).Length > .0005) line.Add(s.Point.Value);
            }
            Flush();
        }
        return strokes;
    }

    /// <summary>Flat ribbons just proud of the board, one mesh per colour.</summary>
    internal static Model3DGroup Build(IReadOnlyList<UrdfInkStroke> strokes)
    {
        var group = new Model3DGroup();
        foreach (var byColor in strokes.GroupBy(s => s.Color))
        {
            var mesh = new MeshGeometry3D();
            foreach (var stroke in byColor)
            {
                var lift = stroke.Normal * .0012; double half = UrdfWhiteboardMarkers.InkWidth / 2;
                var points = stroke.Points;
                if (points.Count == 1)
                {
                    var any = Math.Abs(stroke.Normal.Z) < .9 ? new Vector3D(0, 0, 1) : new Vector3D(1, 0, 0);
                    var u = Vector3D.CrossProduct(stroke.Normal, any); u.Normalize(); var v = Vector3D.CrossProduct(stroke.Normal, u);
                    Quad(mesh, points[0] - u * half - v * half + lift, points[0] + u * half - v * half + lift, points[0] + u * half + v * half + lift, points[0] - u * half + v * half + lift);
                    continue;
                }
                for (int i = 0; i + 1 < points.Count; i++)
                {
                    var along = points[i + 1] - points[i]; if (along.Length < 1e-9) continue; along.Normalize();
                    var side = Vector3D.CrossProduct(stroke.Normal, along); side.Normalize(); side *= half;
                    // Extend each segment by half a width so joints and ends are round enough at marker scale.
                    var a = points[i] - along * half; var b = points[i + 1] + along * half;
                    Quad(mesh, a - side + lift, b - side + lift, b + side + lift, a + side + lift);
                }
            }
            if (mesh.Positions.Count == 0) continue;
            mesh.Freeze();
            var material = new MaterialGroup();
            material.Children.Add(new DiffuseMaterial(new SolidColorBrush(byColor.Key)));
            material.Children.Add(new EmissiveMaterial(new SolidColorBrush(Color.FromRgb((byte)(byColor.Key.R / 4), (byte)(byColor.Key.G / 4), (byte)(byColor.Key.B / 4)))));
            material.Freeze();
            group.Children.Add(new GeometryModel3D(mesh, material) { BackMaterial = material });
        }
        return group;
    }
    private static void Quad(MeshGeometry3D mesh, Point3D a, Point3D b, Point3D c, Point3D d)
    {
        int i = mesh.Positions.Count;
        mesh.Positions.Add(a); mesh.Positions.Add(b); mesh.Positions.Add(c); mesh.Positions.Add(d);
        foreach (int k in new[] { 0, 1, 2, 0, 2, 3 }) mesh.TriangleIndices.Add(i + k);
    }
}
