using System.Text.Json.Serialization;

namespace ServoAnimator;

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum MovieHardwareOutput { UseMovieDefault, UrdfOnly, HardwareAndUrdf }

public static class MovieHardwareRouting
{
    public static MovieHardwareOutput Effective(MovieHardwareOutput block, MovieHardwareOutput movieDefault) => block switch
    {
        MovieHardwareOutput.HardwareAndUrdf => MovieHardwareOutput.HardwareAndUrdf,
        MovieHardwareOutput.UseMovieDefault when movieDefault == MovieHardwareOutput.HardwareAndUrdf => MovieHardwareOutput.HardwareAndUrdf,
        _ => MovieHardwareOutput.UrdfOnly,
    };

    public static MovieHardwareOutput For(MovieDocument movie, int index) =>
        movie.SequenceHardwareOutputs != null && index >= 0 && index < movie.SequenceHardwareOutputs.Count
            ? movie.SequenceHardwareOutputs[index] : MovieHardwareOutput.UseMovieDefault;
}
