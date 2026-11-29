using System.IO;
namespace ServoAnimator;

// WPF tracks selected items by identity while the triangle count updates the label.
public sealed class RobotModelChoice(string name, string file) : System.ComponentModel.INotifyPropertyChanged
{
    public string Name { get; } = name;
    public string File { get; } = file;
    private long? _triangleCount;
    public long? TriangleCount
    {
        get => _triangleCount;
        set
        {
            if (_triangleCount == value) return;
            _triangleCount = value;
            PropertyChanged?.Invoke(this, new(nameof(DisplayName)));
        }
    }
    public string DisplayName => TriangleCount is long count
        ? Name + " (" + (count / 1_000_000.0).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + "M Triangles)"
        : Name;
    public override string ToString() => DisplayName;
    public event System.ComponentModel.PropertyChangedEventHandler PropertyChanged;
}

public static class ModelLocations
{
    public const string Robots = "Models/Robots";
    public const string Scenery = "Models/Scenery";
    public static string Folder(string root, bool scenery) => Path.Combine(root, scenery ? Scenery : Robots);
    public static IReadOnlyList<RobotModelChoice> ListRobots(string root)
    {
        string folder = Path.GetFullPath(Folder(root, false));
        if (!Directory.Exists(folder)) return [];
        var models = Directory.EnumerateFiles(folder, "*.urdf", new EnumerationOptions
        {
            RecurseSubdirectories = true, IgnoreInaccessible = true,
            AttributesToSkip = FileAttributes.ReparsePoint
        }).Select(file => new RobotModelChoice(RobotName(root, file), file));
        return models.GroupBy(model => model.Name, StringComparer.OrdinalIgnoreCase)
            .SelectMany(group => group.Count() == 1 ? group : group.Select(model =>
                new RobotModelChoice(model.Name + " (" + Path.GetFileNameWithoutExtension(model.File) + ")", model.File)))
            .OrderBy(model => model.Name, StringComparer.OrdinalIgnoreCase)
            .ThenBy(model => model.File, StringComparer.OrdinalIgnoreCase).ToArray();
    }
    public static string RobotName(string root, string file)
    {
        string folder = Path.GetFullPath(Folder(root, false)) + Path.DirectorySeparatorChar;
        string parent = Path.GetDirectoryName(file);
        string modelFolder = Path.GetFileName(parent);
        string name = parent != null && parent.StartsWith(folder, StringComparison.OrdinalIgnoreCase)
            ? modelFolder : Path.GetFileNameWithoutExtension(file);
        return KnownRobotName(modelFolder) ?? KnownRobotName(name) ?? name;
    }

    private static string KnownRobotName(string name) => name?.ToUpperInvariant() switch
    {
        "JOHNNY5FULLBODY" => "Full Detail",
        "JOHNNY5MIX" or "LIGHTWEIGHT" => "Light Weight",
        "MEDIUMWEIGHT" => "Medium Weight",
        "JOHNNY5HEAD" => "Head Only",
        "JOHNNY5LOWPOLY" => "Early LowPoly",
        _ => null
    };

    public static string DefaultRobot(string root)
    {
        foreach (string relative in new[] { "Models/Robots/Johnny5FullBody/johnny5_head.urdf", "Models/Robots/Johnny5Head/johnny5_head.urdf" })
        {
            string file = Path.Combine(root, relative);
            if (File.Exists(file)) return file;
        }
        string legacy = Path.Combine(AppContext.BaseDirectory, "Models", "johnny5_head.urdf");
        return File.Exists(legacy) ? legacy : Path.Combine(AppContext.BaseDirectory, "johnny5_head.urdf");
    }
    public static string DefaultScenery(string root)
    {
        string file = Path.Combine(root, "Models/Scenery/MatrixConstruct/MatrixConstruct_backdrop.urdf");
        return File.Exists(file) ? file : Path.Combine(AppContext.BaseDirectory, "Models", "MatrixConstruct_backdrop.urdf");
    }
}
