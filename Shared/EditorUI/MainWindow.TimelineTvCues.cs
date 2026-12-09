using System.IO;

namespace ServoAnimator;

public partial class MainWindow
{
    private static Dictionary<double, string> TimelineTvCues(IEnumerable<ServoCommand> commands)
    {
        var result = new Dictionary<double, string>();
        foreach (var command in commands)
        {
            if (command.Servo != ServoNames.TvShow || command.Disable) continue;
            try
            {
                var settings = TvShowCommand.Read(command.TextValue);
                result[ServoCommand.TimeKey(command.OffsetSeconds)] = settings.IsBlank ? "Blank screen" : Path.GetFileName(settings.Path);
            }
            catch (Exception ex) when (ex is IOException or System.Text.Json.JsonException or InvalidDataException) { }
        }
        return result;
    }
}
