namespace ServoAnimator;

/// <summary>Scene presets supply environment and staging, never a robot model.</summary>
public sealed class SceneApplyOptions
{
    public bool Background { get; set; } = true;
    public bool Camera { get; set; }
    public bool Placement { get; set; }
    public bool Props { get; set; }
    public static SceneApplyOptions Full => new() { Camera=true, Placement=true, Props=true };
}

public static class SceneSettings
{
    public static BackdropCommand Merge(BackdropCommand current, BackdropCommand incoming, SceneApplyOptions apply)
    {
        var result=BackdropCommand.Read(current.ToJson());
        var before=(result.Background.Stage??new()).Clone();
        var source=incoming.Background.Stage??new();
        if(apply.Background) result.Background=incoming.Background.Clone();
        var stage=result.Background.Stage??=new();
        var placement=apply.Placement?source:before;
        stage.RobotX=placement.RobotX;stage.RobotY=placement.RobotY;stage.HeadingDegrees=placement.HeadingDegrees;
        var camera=apply.Camera?source:before;
        stage.RobotFraming=camera.RobotFraming?.Clone();
        stage.ViewPanX=camera.ViewPanX;stage.ViewPanY=camera.ViewPanY;stage.ViewPanZ=camera.ViewPanZ;
        stage.ViewZoomPercent=camera.ViewZoomPercent;stage.ViewYawDegrees=camera.ViewYawDegrees;
        stage.EdgeMarginPercent=camera.EdgeMarginPercent;stage.MovementMode=camera.MovementMode;
        stage.PreserveRobotFraming=camera.PreserveRobotFraming;
        stage.Props=(apply.Props?source.Props:before.Props)?.Select(p=>p with {}).ToList();
        result.Framing=apply.Camera?incoming.Framing?.Clone():current.Framing?.Clone();
        result.SceneFile="";result.Apply=null;
        return result;
    }
}
