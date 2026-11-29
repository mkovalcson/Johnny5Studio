using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Media3D;
namespace ServoAnimator;
internal sealed partial class UrdfPropEditorWindow
{
    private readonly Slider[] placementSliders=new Slider[7];
    private readonly ComboBox parentProp=new(){MinWidth=200};
    private readonly TextBlock placementContext=new(){TextWrapping=TextWrapping.Wrap,Margin=new(0,5,0,7)};
    private void BuildPlacementSliders(Panel panel)
    {
        Label(panel,"Position, orientation and size");panel.Children.Add(placementContext);
        string[] labels=["X — forward / back (m)","Y — left / right (m)","Height (m)","Yaw (degrees)","Pitch (degrees)","Roll (degrees)","Scale"];
        for(int i=0;i<7;i++)
        {
            int index=i;
            var row=new Grid{Margin=new(0,3,0,5)};
            row.ColumnDefinitions.Add(new());row.ColumnDefinitions.Add(new(){Width=new(88)});
            row.RowDefinitions.Add(new(){Height=GridLength.Auto});row.RowDefinitions.Add(new(){Height=GridLength.Auto});
            var label=new TextBlock{Text=labels[i]};Grid.SetColumnSpan(label,2);row.Children.Add(label);
            var slider=new Slider{Minimum=i<2?-20:i==2?-10:i<6?-180:.05,Maximum=i<2?20:i==2?10:i<6?180:5,
                SmallChange=i<3?.01:i<6?1:.01,LargeChange=i<3?.1:i<6?10:.1,Margin=new(0,4,8,0)};
            System.Windows.Automation.AutomationProperties.SetName(slider,labels[i]);
            placementSliders[i]=slider;Grid.SetRow(slider,1);row.Children.Add(slider);
            Grid.SetColumn(coordinates[i],1);Grid.SetRow(coordinates[i],1);row.Children.Add(coordinates[i]);panel.Children.Add(row);
            slider.ValueChanged+=(_,_)=>{if(loading)return;loading=true;coordinates[index].Text=slider.Value.ToString("0.####",CultureInfo.CurrentCulture);loading=false;CoordinateEdited();};
            coordinates[i].TextChanged+=(_,_)=>
            {
                if(loading)return;
                if(double.TryParse(coordinates[index].Text,NumberStyles.Float,CultureInfo.CurrentCulture,out var value)&&double.IsFinite(value))
                {loading=true;SetSliderValue(index,value);loading=false;}
                CoordinateEdited();
            };
        }
    }
    private void SetSliderValue(int index,double value)
    {
        var slider=placementSliders[index];if(slider==null)return;
        if(value<slider.Minimum)slider.Minimum=value;
        if(value>slider.Maximum)slider.Maximum=value;
        slider.Value=value;
    }
    private void CoordinateEdited()
    {
        if(action.SelectedItem is UrdfPropAction.Attach)
        {loading=true;keep.IsChecked=false;loading=false;}
        Changed();
    }
    private void LoadParentChoices()
    {
        var ids=preceding.SelectMany(c=>UrdfPropCommand.Read(c.TextValue).Props).Concat(Result.Props)
            .Select(p=>p.Id).Where(id=>!id.Equals(selected?.Id,StringComparison.OrdinalIgnoreCase)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        if(!string.IsNullOrWhiteSpace(selected?.ParentId)&&!ids.Contains(selected.ParentId))ids.Add(selected.ParentId);
        parentProp.ItemsSource=ids;parentProp.SelectedItem=selected?.ParentId;
    }
    private void UpdatePlacementControls()
    {
        bool parent=anchor.SelectedItem is UrdfPropAnchor.Prop;
        bool attached=selected?.Action==UrdfPropAction.Attach;
        bool place=selected?.Action==UrdfPropAction.Place;
        anchor.IsEnabled=place||attached;parentProp.IsEnabled=parent&&(place||attached);
        floor.IsEnabled=!parent&&!attached;
        bool height=!floor.IsChecked.GetValueOrDefault()||attached||parent;
        coordinates[2].IsEnabled=placementSliders[2].IsEnabled=height;
        placementContext.Text=parent?"Offsets relative to "+(parentProp.SelectedItem??"the selected parent prop")+"."
            :attached?"Offsets relative to the selected hand. Editing an offset aligns the prop to that hand."
            :floor.IsChecked==true?"Backdrop coordinates. Height stays locked to the floor while you move or rotate the prop."
            :"Backdrop coordinates. Each slider updates the preview immediately.";
    }
    internal void CheckPlacementPreview(Action<bool,string> check)
    {
        check(placementSliders.All(s=>s!=null),"The prop editor provides individual position, orientation and scale sliders.");
        if(selected==null)return;
        var id=selected.Id;var before=preview.PropRenderedTransform(id);
        var child=Result.Props.FirstOrDefault(p=>p.ParentId==id);
        var childBefore=child==null?null:preview.PropRenderedTransform(child.Id);
        double x=placementSliders[0].Value;placementSliders[0].Value=x+.25;
        check(Math.Abs(selected.Placement.X-x-.25)<1e-6 && preview.PropRenderedTransform(id)!=before,
            "Moving the X slider updates both the prop cue and its live rendered placement.");
        if(child!=null)check(preview.PropRenderedTransform(child.Id)!=childBefore,"The marker moves live with its whiteboard when the board slider changes.");
        var moved=preview.PropRenderedTransform(id);placementSliders[3].Value+=15;
        check(preview.PropRenderedTransform(id)!=moved,"The orientation slider rotates the visible prop immediately.");
        if(selected.Placement.KeepOnFloor==true && selected.Anchor==UrdfPropAnchor.Scene)
            check(!placementSliders[2].IsEnabled,"Floor-standing props keep their height locked while placement sliders remain editable.");
    }
}
