using System.Windows;
using System.Windows.Controls;
namespace ServoAnimator;
internal sealed class SceneApplyOptionsWindow:Window
{
    internal SceneApplyOptions Result {get;private set;}
    internal SceneApplyOptionsWindow(string name,SceneApplyOptions initial=null)
    {
        Title="Apply Scene Preset";Width=470;SizeToContent=SizeToContent.Height;ResizeMode=ResizeMode.NoResize;WindowStartupLocation=WindowStartupLocation.CenterOwner;
        SetResourceReference(BackgroundProperty,"AppBackground");SetResourceReference(ForegroundProperty,"PrimaryText");
        var panel=new StackPanel{Margin=new Thickness(18)};panel.SetResourceReference(Panel.BackgroundProperty,"AppBackground");Content=panel;
        panel.Children.Add(new TextBlock{Text=name,FontSize=17,FontWeight=FontWeights.SemiBold,TextWrapping=TextWrapping.Wrap});
        panel.Children.Add(new TextBlock{Text="Choose what this preset changes. The sequence's robot model is retained.",TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,8,0,12)});
        initial??=new();
        CheckBox Field(string text,bool value){var box=new CheckBox{Content=text,IsChecked=value,Margin=new Thickness(0,5,0,5)};panel.Children.Add(box);return box;}
        var background=Field("Background",initial.Background);
        var camera=Field("Camera / framing",initial.Camera);
        var placement=Field("Robot starting position and heading",initial.Placement);
        var props=Field("Placed props",initial.Props);
        var buttons=new WrapPanel{Margin=new Thickness(0,14,0,0)};panel.Children.Add(buttons);
        var only=new Button{Content="Background only",Margin=new Thickness(3)};buttons.Children.Add(only);
        only.Click+=(_,_)=>{background.IsChecked=true;camera.IsChecked=placement.IsChecked=props.IsChecked=false;};
        var all=new Button{Content="Full setup",Margin=new Thickness(3)};buttons.Children.Add(all);all.Click+=(_,_)=>background.IsChecked=camera.IsChecked=placement.IsChecked=props.IsChecked=true;
        var apply=new Button{Content="Apply",IsDefault=true,Margin=new Thickness(3)};buttons.Children.Add(apply);
        apply.Click+=(_,_)=>{Result=new(){Background=background.IsChecked==true,Camera=camera.IsChecked==true,Placement=placement.IsChecked==true,Props=props.IsChecked==true};DialogResult=true;};
        var cancel=new Button{Content="Cancel",IsCancel=true,Margin=new Thickness(3)};buttons.Children.Add(cancel);
    }
}
