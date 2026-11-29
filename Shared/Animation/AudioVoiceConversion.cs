using System.Text.Json.Serialization;

namespace ServoAnimator;

/// <summary>The source and most recently accepted conversion of a Play cue.</summary>
public sealed record AudioVoiceConversion(
    [property: JsonPropertyName("sourcePath")] string SourcePath,
    [property: JsonPropertyName("convertedPath")] string ConvertedPath,
    [property: JsonPropertyName("model")] string Model,
    [property: JsonPropertyName("index")] string Index,
    [property: JsonPropertyName("pitch")] int Pitch);
