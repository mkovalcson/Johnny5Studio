using System.IO;
using System.Text.Json;

namespace ServoAnimator;

/// <summary>Explicit Config-root entry points for applications that host multiple scenes/models.</summary>
public static class ConfigurationStore
{
    public static ServoConfiguration LoadServos(string root)
    {
        string file = Path.Combine(root, "ServoConfig.json");
        return File.Exists(file) ? ServoConfiguration.Load(file) : ServoConfiguration.CreateDefault();
    }

    public static string UrdfProfilePath(string root, string modelFile = null)
    {
        modelFile ??= UrdfModelSettings.Load(root).SelectedFile;
        return Path.ChangeExtension(Path.GetFullPath(modelFile, Path.GetFullPath(root)), ".URDFconfig.json");
    }

    public static string UrdfConfigPath(string root, string modelFile = null)
    {
        string profile = UrdfProfilePath(root, modelFile);
        return File.Exists(profile) ? profile : Path.Combine(root, "URDFconfig.json");
    }

    public static UrdfConfiguration LoadUrdf(string root, string modelFile = null)
    {
        using var context = ConfigurationContext.Use(root);
        modelFile ??= UrdfModelSettings.Load(root).SelectedFile;
        string file = UrdfConfigPath(root, modelFile);
        var settings = File.Exists(file) ? UrdfConfiguration.Load(file, modelFile, root) : UrdfConfiguration.CreateDefault(modelFile);
        // Missing stage settings are resolved relative to this Config, not another host's Paths.json.
        if (!File.Exists(file)) settings.Presentation.Stage.ModelFile = ModelLocations.DefaultScenery(root);
        UrdfRenderDefaults.LoadInto(root, modelFile, settings.Rendering);
        return settings;
    }

    public static void SaveUrdfModel(UrdfConfiguration config, string path, string root, string modelFile)
    {
        // Retain embedded values as a legacy fallback when an independent render file exists.
        var model = config;
        if (File.Exists(UrdfRenderDefaults.PathFor(root, modelFile)))
        {
            string legacyPath = File.Exists(path) ? path : UrdfConfigPath(root, modelFile);
            var legacy = File.Exists(legacyPath)
                ? UrdfRenderDefaults.Capture(UrdfConfiguration.Load(legacyPath, modelFile, root).Rendering) : new UrdfRenderDefaults();
            model = config.WithRenderDefaults(legacy);
        }
        model.Save(path, root);
    }

    // Read scene data without applying a desktop camera or importing images during VR playback.
    // Editor-side Read/Validate adds the existing complete-scene and asset validation.
    public static BackgroundLibraryItem ReadScene(string root, string reference)
    {
        using var context = ConfigurationContext.Use(root);
        string file = ConfigurationPaths.ResolveAsset(root, reference);
        return JsonSerializer.Deserialize<BackgroundLibraryItem>(File.ReadAllText(file), new JsonSerializerOptions
        {
            PropertyNameCaseInsensitive = true,
            AllowTrailingCommas = true,
            ReadCommentHandling = JsonCommentHandling.Skip
        }) ?? throw new InvalidDataException("The scene file is empty.");
    }
}
