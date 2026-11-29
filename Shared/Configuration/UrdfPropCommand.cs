using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace ServoAnimator;

public enum UrdfPropPlacementType { Movable, FloorStanding, FixedScenery }
public enum UrdfPropAction { Place, Attach, Release, Hide, Show }
public enum UrdfPropAnchor { Scene, LeftHand, RightHand, Prop }

public sealed class UrdfPropDefaults
{
    public UrdfPropPlacementType PlacementType { get; set; }
    public bool KeepOnFloor { get; set; }
    // A contact point in model coordinates. Null uses the actual transformed mesh bounds.
    public double? FloorContactZ { get; set; }
    public static UrdfPropDefaults Read(string root, string file)
    {
        var path = new UrdfPropPlacement(file).Resolve(root);
        string metadata = path + ".prop.json";
        if (File.Exists(metadata)) return JsonSerializer.Deserialize<UrdfPropDefaults>(File.ReadAllText(metadata), UrdfPropCommand.Json) ?? new();
        bool floor = Path.GetFileName(Path.GetDirectoryName(path)).Equals("MobileWhiteboard", StringComparison.OrdinalIgnoreCase);
        return new() { PlacementType = floor ? UrdfPropPlacementType.FloorStanding : UrdfPropPlacementType.Movable, KeepOnFloor = floor };
    }
    public void Save(string root, string file)
    {
        if (!Enum.IsDefined(PlacementType) || FloorContactZ.HasValue && !double.IsFinite(FloorContactZ.Value))
            throw new InvalidDataException("Invalid prop defaults.");
        File.WriteAllText(new UrdfPropPlacement(file).Resolve(root) + ".prop.json", JsonSerializer.Serialize(this, UrdfPropCommand.Json));
    }
}

public sealed class UrdfPropCue
{
    public string Id { get; set; } = "Prop 1";
    public UrdfPropAction Action { get; set; }
    public UrdfPropAnchor Anchor { get; set; }
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)]
    public string ParentId { get; set; }
    public UrdfPropPlacement Placement { get; set; } = new(UrdfPropLibrary.RemoteFile);
    public bool KeepWorldPosition { get; set; } = true;
    public double TransitionSeconds { get; set; }
    public UrdfPropCue Clone() => JsonSerializer.Deserialize<UrdfPropCue>(JsonSerializer.Serialize(this, UrdfPropCommand.Json), UrdfPropCommand.Json);
    public void Validate(string root = null)
    {
        if (string.IsNullOrWhiteSpace(Id) || Id.Length > 100 || Id.Any(char.IsControl)) throw new InvalidDataException("Give each prop a name of 1–100 characters.");
        if (!Enum.IsDefined(Action) || !Enum.IsDefined(Anchor)) throw new InvalidDataException("Choose a valid prop action and attachment.");
        if (!double.IsFinite(TransitionSeconds) || TransitionSeconds < 0 || TransitionSeconds > 3600) throw new InvalidDataException("Prop move duration must be between 0 and 3600 seconds.");
        if(Anchor==UrdfPropAnchor.Prop && (string.IsNullOrWhiteSpace(ParentId)||ParentId.Equals(Id,StringComparison.OrdinalIgnoreCase)))
            throw new InvalidDataException("Choose a different prop as the parent.");
        if (Action == UrdfPropAction.Attach && Anchor == UrdfPropAnchor.Scene) throw new InvalidDataException("Choose a hand for Attach.");
        if (Placement == null) throw new InvalidDataException("Choose a prop model.");
        Placement.ValidateCoordinates();
        if (root != null) Placement.Resolve(root);
    }
}

public sealed class UrdfPropCommand
{
    public List<UrdfPropCue> Props { get; set; } = new();
    public static readonly JsonSerializerOptions Json = new() { PropertyNameCaseInsensitive = true, WriteIndented = true, Converters = { new JsonStringEnumConverter() } };
    public static UrdfPropCommand Read(string text)
    {
        var result = string.IsNullOrWhiteSpace(text) ? new() : JsonSerializer.Deserialize<UrdfPropCommand>(text, Json) ?? throw new InvalidDataException("Invalid prop command.");
        result.Validate(); return result;
    }
    public void Validate(string root = null)
    {
        if (Props == null || Props.Count > 128) throw new InvalidDataException("Use up to 128 props at one timeline point.");
        if (Props.Select(p => p?.Id).Distinct(StringComparer.OrdinalIgnoreCase).Count() != Props.Count) throw new InvalidDataException("Use each prop name once at a timeline point.");
        foreach (var cue in Props) (cue ?? throw new InvalidDataException("Invalid prop cue.")).Validate(root);
    }
    public string ToJson() { Validate(); return JsonSerializer.Serialize(this, Json); }
}

public sealed class UrdfGripPreset
{
    public string Name { get; set; } = "Grip";
    public UrdfPropCue Prop { get; set; } = new() { Action = UrdfPropAction.Attach, Anchor = UrdfPropAnchor.RightHand, KeepWorldPosition = false };
    public Dictionary<ServoNames, double> Fingers { get; set; } = new();
    public void Validate(string root)
    {
        Prop.Validate(root);
        if (Prop.Action != UrdfPropAction.Attach || Prop.Anchor is not (UrdfPropAnchor.LeftHand or UrdfPropAnchor.RightHand) || Prop.KeepWorldPosition) throw new InvalidDataException("A grip preset needs a hand-relative attachment.");
        var allowed = BodyControlCatalog.HandMembers(Prop.Anchor == UrdfPropAnchor.LeftHand ? ServoNames.B_OpenLeftHand : ServoNames.B_OpenRightHand).Select(c => c.Servo).ToHashSet();
        if (Fingers == null || Fingers.Any(p => !allowed.Contains(p.Key) || !double.IsFinite(p.Value) || p.Value < -100 || p.Value > 100)) throw new InvalidDataException("The grip contains invalid finger controls.");
    }
}
