using System.Text.Json;
namespace Johnny5VR;
internal static class VrSequenceSceneChecks
{
    internal static void Run()
    {
        string root=Path.Combine(Path.GetTempPath(),"J5-VR-SceneOwnership-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(root);
        string robot=Path.Combine(root,"robot.urdf"),other=Path.Combine(root,"other.urdf"),background=Path.Combine(root,"background.urdf"),starting=Path.Combine(root,"starting.urdf");
        foreach(string file in new[]{robot,other,background,starting})File.WriteAllText(file,"<robot name=\"test\"><link name=\"root\"/></robot>");
        new ServoAnimator.UrdfModelSettings {ModelFile=robot}.Save(root);
        string scene=Path.Combine(root,"old-scene.json");
        File.WriteAllText(scene,JsonSerializer.Serialize(new ServoAnimator.BackgroundLibraryItem{Name="Legacy",RobotModelFile=other,Settings=new(){
            Framing=new(),Background=new(){BackgroundMode=ServoAnimator.UrdfBackgroundMode.Urdf3D,Stage=new(){ModelFile=background}}}}));
        void Check(bool ok,string text){if(!ok)throw new Exception(text);Console.WriteLine("PASS: "+text);}
        bool Same(string a,string b)=>Path.GetFullPath(Path.Combine(root,a))==Path.GetFullPath(b);
        var selected=PlaybackLibrary.Scene(root,scene,robot,background);
        Check(Same(selected.Robot,robot),"VR legacy scenes retain the selected robot model.");
        var setup=new ServoAnimator.BackdropCommand{Framing=new(),Background=new(){BackgroundMode=ServoAnimator.UrdfBackgroundMode.Urdf3D,Stage=new(){ModelFile=starting,RobotX=4}}};
        selected=PlaybackLibrary.Scene(root,scene,robot,background,startingSetup:setup.ToJson());
        Check(Same(selected.Backdrop,starting)&&selected.Stage?.RobotX==4,"VR playback reads the sequence's starting 3D background and placement.");
        selected=PlaybackLibrary.Scene(root,scene,robot,background,robotOverride:other,startingSetup:setup.ToJson());
        Check(Same(selected.Robot,other),"Explicit sequence robot selection remains authoritative in VR.");
    }
}
