using System.IO;
using System.Text.Json;

namespace ServoAnimator;

public sealed class UrdfRenderDefaults
{
    public UrdfRenderer SelectedRenderer { get; set; }
    public bool KeepRenderingWhileIdle { get; set; }
    public bool SmoothCurvedBodySurfaces { get; set; } = true;
    public UrdfRenderProfile Wpf { get; set; } = new();
    public UrdfRenderProfile Direct3D11 { get; set; } = new();

    public static UrdfRenderDefaults Capture(UrdfRenderingSettings settings) => new()
    {
        SelectedRenderer = settings.SelectedRenderer,
        KeepRenderingWhileIdle = settings.KeepRenderingWhileIdle,
        SmoothCurvedBodySurfaces = settings.SmoothCurvedBodySurfaces,
        Wpf = settings.Wpf.Clone(),
        Direct3D11 = settings.Direct3D11.Clone()
    };

    public void ApplyTo(UrdfRenderingSettings settings)
    {
        settings.SelectedRenderer = SelectedRenderer;
        settings.KeepRenderingWhileIdle = KeepRenderingWhileIdle;
        settings.SmoothCurvedBodySurfaces = SmoothCurvedBodySurfaces;
        settings.Wpf = Wpf?.Clone() ?? new();
        settings.Direct3D11 = Direct3D11?.Clone() ?? new();
        settings.Normalize();
    }

    public static string PathFor(string root, string modelFile = null) =>
        ConfigurationStore.UrdfProfilePath(root, modelFile)[..^".URDFconfig.json".Length] + ".URDFrender.json";

    internal static void LoadInto(string root, string modelFile, UrdfRenderingSettings settings)
    {
        string path = PathFor(root, modelFile);
        if (!File.Exists(path)) return;
        var defaults = JsonSerializer.Deserialize<UrdfRenderDefaults>(File.ReadAllText(path));
        if (defaults == null) throw new InvalidDataException("The URDF render settings file is empty.");
        defaults.ApplyTo(settings);
    }

    public void Save(string root, string modelFile)
    {
        string path = PathFor(root, modelFile);
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        string temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllText(temporary, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
            File.Move(temporary, path, overwrite: true);
        }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
    }
}
