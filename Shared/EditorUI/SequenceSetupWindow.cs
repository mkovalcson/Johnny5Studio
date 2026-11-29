using System.IO;
using System.Windows;
using System.Windows.Controls;
namespace ServoAnimator;
internal sealed class SequenceSetupWindow:Window
{
    private sealed record Choice(string Name,string File){public override string ToString()=>Name;}
    internal BackdropCommand Result {get;private set;}
    internal string RobotModelFile {get;private set;}
    internal SequenceSetupWindow(string root,BackdropCommand starting,string model)
    {
        Title="Sequence Setup";Width=660;SizeToContent=SizeToContent.Height;MaxHeight=800;WindowStartupLocation=WindowStartupLocation.CenterOwner;
        SetResourceReference(BackgroundProperty,"AppBackground");SetResourceReference(ForegroundProperty,"PrimaryText");
        var panel=new StackPanel{Margin=new Thickness(18)};panel.SetResourceReference(Panel.BackgroundProperty,"AppBackground");Content=new ScrollViewer{Content=panel,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
        var draft=BackdropCommand.Read(starting.ToJson());
        panel.Children.Add(new TextBlock{Text="Starting setup for this sequence",FontSize=18,FontWeight=FontWeights.SemiBold});
        panel.Children.Add(new TextBlock{Text="Timeline background, camera, placement and prop commands take over at their own times. Scene presets do not change the robot model.",TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,8,0,14)});
        panel.Children.Add(new TextBlock{Text="Robot model",Margin=new Thickness(0,5,0,5)});
        var options=new[]{new Choice("Use editor model","")}.Concat(ModelLocations.ListRobots(root).Select(m=>new Choice(m.Name,ConfigPathService.Reference(root,m.File)))).ToList();
        if(!options.Any(c=>c.File==model))options.Add(new(Path.GetFileNameWithoutExtension(model)+" (unavailable)",model));
        var robot=new ComboBox{ItemsSource=options,DisplayMemberPath="Name",SelectedItem=options.FirstOrDefault(c=>c.File==model),MinWidth=260,HorizontalAlignment=HorizontalAlignment.Left};panel.Children.Add(robot);
        var summary=new TextBlock{TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,14,0,10)};panel.Children.Add(summary);
        void Refresh(){summary.Text="Starting background: "+(draft.Background.BackgroundMode switch{UrdfBackgroundMode.Urdf3D=>"3D URDF",UrdfBackgroundMode.Image=>"2D Backdrop",UrdfBackgroundMode.MovingImage=>"Moving Backdrop",UrdfBackgroundMode.Color=>"Solid Color",_=>"Studio"})+"\n"+(draft.Background.BackgroundMode==UrdfBackgroundMode.Urdf3D?Path.GetFileNameWithoutExtension(draft.Background.Stage?.ModelFile):draft.Background.BackgroundMode is UrdfBackgroundMode.Image or UrdfBackgroundMode.MovingImage?draft.Background.BackgroundImage:draft.Background.BackgroundColor);}
        var status=new TextBlock{TextWrapping=TextWrapping.Wrap};
        void Button(string text,Action action){var button=new Button{Content=text,Margin=new Thickness(0,4,0,4),HorizontalAlignment=HorizontalAlignment.Left};panel.Children.Add(button);button.Click+=(_,_)=>{try{action();Refresh();}catch(Exception ex){status.Text=ex.Message;}};}
        Button("Edit starting background, camera and placement…",()=>{var edit=new BackdropEditorWindow(draft,root,scene:true){Owner=this,Title="Sequence Starting Setup"};if(edit.ShowDialog()==true)draft=edit.Result;});
        Button("Choose background preset…",()=>{var library=new BackgroundLibraryWindow(root,draft,selectOnly:true){Owner=this};if(library.ShowDialog()==true&&library.Selected!=null)draft=SceneSettings.Merge(draft,library.Selected.Settings,new());});
        Button("Apply scene preset…",()=>{var library=new BackgroundLibraryWindow(root,draft,selectOnly:true,scenes:true){Owner=this};if(library.ShowDialog()!=true||library.Selected==null)return;var scope=new SceneApplyOptionsWindow(library.Selected.Name){Owner=this};if(scope.ShowDialog()==true)draft=SceneSettings.Merge(draft,library.Selected.Settings,scope.Result);});
        panel.Children.Add(status);
        var row=new WrapPanel{Margin=new Thickness(0,16,0,0)};panel.Children.Add(row);
        var save=new Button{Content="Apply to sequence",IsDefault=true,Margin=new Thickness(3)};row.Children.Add(save);
        save.Click+=(_,_)=>{try{draft.Background.EnsureLocalImage(root);draft.Validate(root);Result=draft;RobotModelFile=(robot.SelectedItem as Choice)?.File??"";DialogResult=true;}catch(Exception ex){status.Text=ex.Message;}};
        var cancel=new Button{Content="Cancel",IsCancel=true,Margin=new Thickness(3)};row.Children.Add(cancel);Refresh();
    }
}
