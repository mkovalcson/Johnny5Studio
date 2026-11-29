using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;

namespace ServoAnimator;

/// <summary>Derived normals for a single model and renderer family. The source mesh stays authoritative.</summary>
public sealed class SurfaceNormalCache
{
    // Bump when the normal algorithm, mesh importer, or cache encoding changes.
    private const int Version = 1;
    private readonly string _directory;
    private readonly Dictionary<string, byte[]> _sourceHashes = new(StringComparer.OrdinalIgnoreCase);

    public SurfaceNormalCache(string modelFile, string renderer, string cacheRoot = null)
    {
        string root = cacheRoot ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "J5Studio", "SurfaceNormals");
        _directory = Path.Combine(root, HashKey(Path.GetFullPath(modelFile).ToUpperInvariant() + "|" + renderer));
    }

    public Entry Open(string source, string variant, int vertexCount)
    {
        try
        {
            if (!_sourceHashes.TryGetValue(source, out var hash))
            {
                using var mesh = File.OpenRead(source);
                _sourceHashes[source] = hash = SHA256.HashData(mesh);
            }
            string path = Path.Combine(_directory, HashKey(source.ToUpperInvariant() + "|" + variant) + ".bin");
            return new Entry(path, hash, checked(vertexCount * 3));
        }
        catch (Exception ex) when (CacheFailure(ex))
        {
            Debug.WriteLine("URDF normal cache unavailable: " + ex.Message);
            return null;
        }
    }

    public static short Pack(double component) =>
        (short)Math.Round(Math.Clamp(component, -1, 1) * short.MaxValue);

    private static string HashKey(string value) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value)));

    private static bool CacheFailure(Exception error) =>
        error is IOException or UnauthorizedAccessException or InvalidDataException;

    public sealed class Entry
    {
        private readonly string _path;
        private readonly byte[] _sourceHash;
        private readonly int _componentCount;

        internal Entry(string path, byte[] sourceHash, int componentCount)
        {
            _path = path;
            _sourceHash = sourceHash;
            _componentCount = componentCount;
        }

        // An empty array means the original normals already match.
        public bool TryRead(out short[] packed)
        {
            packed = null;
            try
            {
                using var file = File.OpenRead(_path);
                using var header = new BinaryReader(file, Encoding.UTF8, leaveOpen: true);
                if (header.ReadInt32() != Version || header.ReadInt32() != _componentCount ||
                    !header.ReadBytes(_sourceHash.Length).AsSpan().SequenceEqual(_sourceHash))
                    return false;
                if (!header.ReadBoolean())
                {
                    if (file.ReadByte() != -1) return false;
                    packed = [];
                    return true;
                }
                using var gzip = new ZLibStream(file, CompressionMode.Decompress);
                var data = new short[_componentCount];
                gzip.ReadExactly(System.Runtime.InteropServices.MemoryMarshal.AsBytes(data.AsSpan()));
                if (gzip.ReadByte() != -1) return false;
                packed = data;
                return true;
            }
            catch (Exception ex) when (CacheFailure(ex))
            {
                return false;
            }
        }

        public void Store(short[] packed)
        {
            string temp = _path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(_path));
                using (var file = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    using var header = new BinaryWriter(file, Encoding.UTF8, leaveOpen: true);
                    header.Write(Version);
                    header.Write(_componentCount);
                    header.Write(_sourceHash);
                    header.Write(packed.Length != 0);
                    header.Flush();
                    if (packed.Length != 0)
                    {
                        using var gzip = new ZLibStream(file, CompressionLevel.Fastest, leaveOpen: true);
                        gzip.Write(System.Runtime.InteropServices.MemoryMarshal.AsBytes(packed.AsSpan()));
                    }
                }
                File.Move(temp, _path, overwrite: true);
            }
            catch (Exception ex) when (CacheFailure(ex))
            {
                Debug.WriteLine("URDF normal cache write skipped: " + ex.Message);
            }
            finally
            {
                try { File.Delete(temp); }
                catch (Exception ex) when (CacheFailure(ex)) { }
            }
        }
    }
}
