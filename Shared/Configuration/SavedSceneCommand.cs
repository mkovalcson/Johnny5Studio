using System.IO;
using System.Text.Json;

namespace ServoAnimator;

public static class SavedSceneCommand
{
    public static BackgroundLibraryItem Read(string root, string file)
    {
        string path = Path.GetFullPath(Path.IsPathRooted(file) ? file : Path.Combine(root, file));
        var item = ConfigurationStore.ReadScene(root, path);
        if (item.Settings?.Framing == null)
            throw new InvalidDataException("Choose a scene preset containing a background and camera settings.");
        if (!string.IsNullOrWhiteSpace(item.Settings.SceneFile))
            throw new InvalidDataException("A saved scene must contain settings, not another scene reference.");
        item.Settings.Background?.EnsureLocalImage(root);
        item.Settings.Validate(root);
        // Retained as legacy metadata only. Scene presets never choose the robot.
        if (!string.IsNullOrWhiteSpace(item.RobotModelFile))
            item.RobotModelFile = Path.GetFullPath(Path.IsPathRooted(item.RobotModelFile) ? item.RobotModelFile : Path.Combine(root, item.RobotModelFile));
        item.FileName = ConfigurationPaths.IsWithin(root, path) ? Path.GetRelativePath(root, path) : path;
        return item;
    }
}
