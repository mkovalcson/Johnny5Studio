using System.Collections.Concurrent;
using System.IO;
using System.Xml.Linq;

namespace ServoAnimator;

/// <summary>Source visual geometry, counted per instance; collision meshes are excluded.</summary>
public static class RobotModelGeometry
{
    private static readonly ConcurrentDictionary<(string Path, long Length, DateTime Modified), long> MeshCounts = new();
    private static readonly ConcurrentDictionary<(string Path, long Length, DateTime Modified), bool> Accessories = new();

    public static bool SupportsAccessory(string file)
    {
        if (string.IsNullOrWhiteSpace(file) || !System.IO.File.Exists(file)) return false;
        var info = new FileInfo(file);
        return Accessories.GetOrAdd((info.FullName, info.Length, info.LastWriteTimeUtc), _ =>
            XDocument.Load(file).Root?.Elements("link").Any(link =>
                ((string)link.Attribute("name"))?.StartsWith("body_laser_", StringComparison.Ordinal) == true) == true);
    }

    public static long CountTriangles(string file, CancellationToken token = default)
    {
        var root = XDocument.Load(file).Root ?? throw new InvalidDataException("Robot model has no root element.");
        long total = 0;
        foreach (var geometry in root.Elements("link").Elements("visual").Elements("geometry"))
        {
            token.ThrowIfCancellationRequested();
            if (geometry.Element("mesh") is { } mesh)
            {
                string reference = (string)mesh.Attribute("filename") ?? throw new InvalidDataException("Mesh filename is missing.");
                if (reference.StartsWith("file://", StringComparison.OrdinalIgnoreCase)) reference = new Uri(reference).LocalPath;
                string path = Path.GetFullPath(reference.Replace('/', Path.DirectorySeparatorChar), Path.GetDirectoryName(Path.GetFullPath(file))!);
                var info = new FileInfo(path);
                var key = (path, info.Length, info.LastWriteTimeUtc);
                total += MeshCounts.GetOrAdd(key, _ => CountMesh(path, token));
            }
            else if (geometry.Element("box") != null) total += 12;
            else if (geometry.Element("cylinder") != null) total += 160;
            else if (geometry.Element("sphere") != null) total += 28 * 18 * 2;
        }
        return total;
    }

    private static long CountMesh(string path, CancellationToken token)
    {
        if (Path.GetExtension(path).Equals(".stl", StringComparison.OrdinalIgnoreCase))
        {
            using var stream = System.IO.File.OpenRead(path);
            if (stream.Length >= 84)
            {
                stream.Position = 80;
                using var reader = new BinaryReader(stream, System.Text.Encoding.UTF8, leaveOpen: true);
                uint count = reader.ReadUInt32();
                if (84L + count * 50L == stream.Length) return count;
            }
            stream.Position = 0;
            using var text = new StreamReader(stream);
            long triangles = 0;
            while (text.ReadLine() is { } line)
            {
                token.ThrowIfCancellationRequested();
                if (line.AsSpan().TrimStart().StartsWith("facet normal", StringComparison.OrdinalIgnoreCase)) triangles++;
            }
            return triangles;
        }
        long faces = 0;
        foreach (string line in System.IO.File.ReadLines(path))
        {
            token.ThrowIfCancellationRequested();
            var fields = line.Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
            if (fields.Length > 3 && fields[0] == "f")
            {
                int comment = Array.FindIndex(fields, field => field.StartsWith('#'));
                int vertices = (comment < 0 ? fields.Length : comment) - 1;
                faces += Math.Max(0, vertices - 2);
            }
        }
        return faces;
    }
}
