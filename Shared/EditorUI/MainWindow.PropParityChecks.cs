using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Media.Media3D;
namespace ServoAnimator;
public partial class MainWindow
{
    internal static void ExportPropParity(string root,string file,string report)
    {
        _workspaceCheckActive=true;var app=new App();app.InitializeComponent();app.ShutdownMode=ShutdownMode.OnExplicitShutdown;
        var window=new MainWindow();
        try
        {
            window._folders=new FolderSettings{ConfigFolder=root};window._doc=AnimationDocument.Load(Path.Combine(root,file));
            string model=ConfigPathService.Resolve(root,window._doc.UrdfRobotModelFile);
            var scene=UrdfScene.Load(model);var view=window.ApiUrdfView;view.PresentationRootOverride=root;view.CancelStartupPreview();view.InstallModel(model,scene,new());
            var config=ConfigurationStore.LoadUrdf(root,model);config.Presentation.BackgroundMode=UrdfBackgroundMode.Color;view.SetUrdfConfiguration(config);
            var tracks=PropTracks(window._doc.Commands,window._doc.SplineServos);
            var initial=window._doc.UrdfSequenceSetup??new BackdropCommand{Background=config.Presentation};
            var resolver=new SceneTimelineResolver(initial,window._doc.Commands,root);
            double Value(ServoNames servo,double time,double fallback=0)=>tracks.GetValueOrDefault(servo)?.At(time)?.Value??fallback;
            var travel=new GroundTravelPath((servo,time)=>Value(servo,time),window._doc.Commands.Select(c=>c.OffsetSeconds),0,0,view.CasterTurnRadius,view.CasterTrail,boundaryTolerance:1e-9);
            var result=new List<object>();
            foreach(double time in new[]{210.598,214,230,250,260})
            {
                var snapshot=resolver.At(time);var frame=(snapshot.Settings.Framing??new UrdfFraming()).Clone();frame.SpinDegrees=Value(ServoNames.URDFSpin,time);frame.RotateDegrees=Value(ServoNames.URDFRotate,time);
                var stage=snapshot.Settings.Background.Stage.Clone();var motion=travel.At(time);stage.RobotX=Value(ServoNames.URDFStageX,time,stage.RobotX*100)/100+motion.X;stage.RobotY=Value(ServoNames.URDFStageY,time,stage.RobotY*100)/100+motion.Y;stage.HeadingDegrees=Value(ServoNames.URDFStageHeading,time,stage.HeadingDegrees);
                var hand=view.SamplePropHand(UrdfPropAnchor.RightHand,PropBodyRows(tracks,time),frame,stage,model);
                result.Add(new{time,hand=new[]{hand.M11,hand.M12,hand.M13,hand.M21,hand.M22,hand.M23,hand.M31,hand.M32,hand.M33,hand.OffsetX,hand.OffsetY,hand.OffsetZ},stage.RobotX,stage.RobotY,stage.HeadingDegrees});
            }
            File.WriteAllText(report,JsonSerializer.Serialize(new{geometry=view.PropParityGeometry(),samples=result},new JsonSerializerOptions{WriteIndented=true}));
        }
        finally{window.CloseWorkspaceViews();app.Shutdown();}
    }
}
public sealed partial class RobotHeadView
{
    internal object PropParityGeometry()=>new{anchor=new[]{_stageRobotAnchor.X,_stageRobotAnchor.Y,_stageRobotAnchor.Z},rotationCenter=new[]{_modelRotateCenter.X,_modelRotateCenter.Y,_modelRotateCenter.Z}};
}
