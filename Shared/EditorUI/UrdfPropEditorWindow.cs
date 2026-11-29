using System.Globalization;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Media3D;
using Microsoft.Win32;

namespace ServoAnimator;

internal sealed partial class UrdfPropEditorWindow : Window
{
    internal UrdfPropCommand Result { get; }
    internal Dictionary<ServoNames,double> GripValues { get; }=new();
    private readonly string root;
    private readonly RobotHeadView preview=new(true);
    private readonly ListBox instances=new(){Height=110};
    private readonly ComboBox library=new(){MinWidth=220};
    private readonly TextBox name=new();
    private readonly TextBox colour=new(){ToolTip="#RRGGBB, for example #1E50C8 (blue), #D02020 (red), #1E9E3C (green), #202020 (black). Blank uses the model's default."};
    private readonly ComboBox action=new(){ItemsSource=Enum.GetValues<UrdfPropAction>()};
    private readonly ComboBox anchor=new(){ItemsSource=Enum.GetValues<UrdfPropAnchor>()};
    private readonly ComboBox placementType=new(){ItemsSource=Enum.GetValues<UrdfPropPlacementType>()};
    private readonly CheckBox floor=new(){Content="Keep on floor"};
    private readonly CheckBox keep=new(){Content="Keep current position when attaching"};
    private readonly CheckBox applyGrip=new(){Content="Write finger / thumb pose to timeline",IsChecked=false};
    private readonly TextBox duration=new(){Text="0"};
    private readonly TextBox[] coordinates=Enumerable.Range(0,7).Select(_=>new TextBox{Width=88}).ToArray();
    private readonly StackPanel fingers=new();
    private readonly Dictionary<ServoNames,Slider> fingerSliders=new();
    private readonly Dictionary<ServoNames,double> editedFingers=new();
    private readonly TextBlock status=new(){TextWrapping=TextWrapping.Wrap,Margin=new(6)};
    private readonly ServoCommand[] preceding;
    private readonly Dictionary<ServoNames,KeyframeTrack> tracks;
    private readonly UrdfFraming initialFrame;
    private readonly UrdfStageSettings initialStage;
    private readonly double time;
    private UrdfPropCue selected;
    private bool loading;
    private UrdfPropFrame currentFrame;

    internal UrdfPropEditorWindow(UrdfPropCommand command,string root,RobotHeadView source,IEnumerable<ServoCommand> commands,double time,IEnumerable<string> splines = null)
    {
        this.root=root;this.time=time;tracks=MainWindow.PropTracks(commands,splines);preceding=commands.Where(c=>c.Servo==ServoNames.URDFProp&&c.OffsetSeconds<time-1e-9).ToArray();
        Result=UrdfPropCommand.Read(command.ToJson());
        foreach(var combo in new[]{action,anchor,placementType})
        {
            var text=new FrameworkElementFactory(typeof(TextBlock));
            text.SetBinding(TextBlock.TextProperty,new System.Windows.Data.Binding{Converter=new ChoiceWords()});combo.ItemTemplate=new DataTemplate{VisualTree=text};
        }
        Title="URDF Prop Editor";Width=1220;Height=850;MinWidth=950;MinHeight=650;WindowStartupLocation=WindowStartupLocation.CenterOwner;
        SetResourceReference(BackgroundProperty,"AppBackground");SetResourceReference(ForegroundProperty,"PrimaryText");
        var dock=new DockPanel{Margin=new(10)};Content=dock;
        var buttons=new WrapPanel{HorizontalAlignment=HorizontalAlignment.Right};DockPanel.SetDock(buttons,Dock.Bottom);dock.Children.Add(buttons);
        Button(buttons,"Cancel",()=>{DialogResult=false;});
        Button(buttons,"Apply to timeline",()=>
        {
            SaveSelected();Result.Validate(root);
            if(applyGrip.IsChecked==true)foreach(var pair in editedFingers)GripValues[pair.Key]=pair.Value;
            DialogResult=true;
        });
        DockPanel.SetDock(status,Dock.Bottom);dock.Children.Add(status);
        var split=new Grid();split.ColumnDefinitions.Add(new(){Width=new(405)});split.ColumnDefinitions.Add(new());dock.Children.Add(split);
        var fields=new StackPanel{Margin=new(0,0,12,0)};
        split.Children.Add(new ScrollViewer{Content=fields,VerticalScrollBarVisibility=ScrollBarVisibility.Auto});
        var visual=new DockPanel();Grid.SetColumn(visual,1);split.Children.Add(visual);
        var tools=new WrapPanel();DockPanel.SetDock(tools,Dock.Top);visual.Children.Add(tools);
        Button(tools,"Focus prop / grip",()=>{if(currentFrame!=null)preview.FocusProp(currentFrame);});
        Button(tools,"Whole robot",()=>preview.ResetPropCamera());
        var hint=new TextBlock{Text="Drag to orbit · Wheel to zoom · Shift+drag to move the selected prop",TextWrapping=TextWrapping.Wrap,Margin=new(5)};
        DockPanel.SetDock(hint,Dock.Bottom);visual.Children.Add(hint);visual.Children.Add(preview);
        Label(fields,"Props at this timeline point");fields.Children.Add(instances);
        var listActions=new WrapPanel();fields.Children.Add(listActions);
        Button(listActions,"Add prop",()=>{SaveSelected();var entry=library.SelectedItem as UrdfPropEntry??UrdfPropLibrary.List(root).First();var cue=new UrdfPropCue{Id=NextName(entry.Name),Placement=UrdfPropPlacement.FromLibrary(root,entry.ModelFile)};Result.Props.Add(cue);RefreshList(cue);});
        Button(listActions,"Use existing prop…",()=>
        {
            SaveSelected();var known=preceding.SelectMany(c=>UrdfPropCommand.Read(c.TextValue).Props).GroupBy(p=>p.Id,StringComparer.OrdinalIgnoreCase).Select(g=>g.Last()).Where(p=>!Result.Props.Any(r=>r.Id.Equals(p.Id,StringComparison.OrdinalIgnoreCase))).ToArray();
            if(known.Length==0)throw new InvalidOperationException("There are no earlier prop instances to use. Add a new prop first.");
            var picker=new Window{Title="Existing prop",Width=420,Height=320,Owner=this,WindowStartupLocation=WindowStartupLocation.CenterOwner};
            var list=new ListBox{ItemsSource=known.Select(p=>p.Id),Margin=new(10)};picker.Content=list;list.MouseDoubleClick+=(_,_)=>{if(list.SelectedIndex>=0)picker.DialogResult=true;};
            if(picker.ShowDialog()==true){var cue=known[list.SelectedIndex].Clone();cue.Action=UrdfPropAction.Attach;cue.Anchor=UrdfPropAnchor.RightHand;cue.KeepWorldPosition=true;Result.Props.Add(cue);RefreshList(cue);}
        });
        Button(listActions,"Remove cue",()=>{if(selected!=null){Result.Props.Remove(selected);selected=null;RefreshList(Result.Props.FirstOrDefault());}});
        Field(fields,"Instance name",name);library.ItemsSource=UrdfPropLibrary.List(root);Field(fields,"Library model",library);
        Field(fields,"Colour — whiteboard markers (#RRGGBB)",colour);
        var import=new WrapPanel();fields.Children.Add(import);Button(import,"Import URDF…",()=>{var picker=new OpenFileDialog{Filter="URDF (*.urdf)|*.urdf"};if(picker.ShowDialog(this)==true){var entry=UrdfPropLibrary.Import(root,picker.FileName);library.ItemsSource=UrdfPropLibrary.List(root);library.SelectedItem=library.Items.Cast<UrdfPropEntry>().First(p=>p.ModelFile==entry.ModelFile);}});
        Field(fields,"Action",action);Field(fields,"Relative to",anchor);Field(fields,"Parent prop",parentProp);Field(fields,"Placement type",placementType);fields.Children.Add(floor);fields.Children.Add(keep);
        Button(fields,"Save model placement defaults",()=>{SaveSelected();if(selected==null)return;new UrdfPropDefaults{PlacementType=selected.Placement.PlacementType??UrdfPropPlacementType.Movable,KeepOnFloor=selected.Placement.KeepOnFloor==true,FloorContactZ=selected.Placement.FloorContactZ}.Save(root,selected.Placement.ModelFile);status.Text="Saved placement defaults for this library model.";});
        var placementSection=new StackPanel();
        fields.Children.Insert(fields.Children.IndexOf(listActions)+1,placementSection);
        BuildPlacementSliders(placementSection);
        Field(fields,"Move / align duration (seconds)",duration);
        Button(fields,"Center prop in selected hand",()=>
        {
            if(anchor.SelectedItem is not UrdfPropAnchor hand||hand is not (UrdfPropAnchor.LeftHand or UrdfPropAnchor.RightHand))throw new InvalidOperationException("Select a hand first.");
            loading=true;action.SelectedItem=UrdfPropAction.Attach;keep.IsChecked=false;floor.IsChecked=false;
            for(int i=0;i<6;i++)coordinates[i].Text="0";loading=false;Changed();
        });
        Label(fields,"Grip — selected hand");fields.Children.Add(applyGrip);fields.Children.Add(fingers);
        var presets=new WrapPanel();fields.Children.Add(presets);Button(presets,"Save grip preset…",SaveGrip);Button(presets,"Load grip preset…",LoadGrip);
        instances.SelectionChanged+=(_,_)=>{if(loading)return;try{SaveSelected();LoadSelected(instances.SelectedItem as UrdfPropCue);}catch(Exception ex){status.Text=ex.Message;}};
        library.SelectionChanged+=(_,_)=>
        {
            if(loading||selected==null||library.SelectedItem is not UrdfPropEntry entry)return;
            var defaults=UrdfPropPlacement.FromLibrary(root,entry.ModelFile);loading=true;
            placementType.SelectedItem=defaults.PlacementType;floor.IsChecked=defaults.KeepOnFloor;loading=false;Changed();
        };
        action.SelectionChanged+=(_,_)=>Changed();anchor.SelectionChanged+=(_,_)=>{if(!loading){BuildFingers();Changed();}};
        placementType.SelectionChanged+=(_,_)=>{if(!loading){if(placementType.SelectedItem is UrdfPropPlacementType type)floor.IsChecked=type==UrdfPropPlacementType.FloorStanding;Changed();}};
        foreach(var check in new[]{floor,keep}){check.Checked+=(_,_)=>Changed();check.Unchecked+=(_,_)=>Changed();}
        parentProp.SelectionChanged+=(_,_)=>Changed();
        name.TextChanged+=(_,_)=>Changed();duration.TextChanged+=(_,_)=>Changed();colour.TextChanged+=(_,_)=>Changed();
        preview.PresentationRootOverride=root;
        if(source!=null&&source.CurrentModelScene!=null)
        {
            preview.PrepareRendererComparison(source);
            foreach(var control in BodyControlCatalog.Controls.Where(c=>!BodyControlCatalog.IsGang(c.Servo)&&!BodyControlCatalog.IsLegacyShoulder(c.Servo)))
                preview.ApplyBodyControl(control.Servo,source.BodyPosition(control.Servo));
        }
        preview.IsHitTestVisible=true;
        preview.PresentationRootOverride=root;
        initialFrame=preview.CaptureCurrentFraming();initialStage=preview.CaptureStage();
        preview.EnablePropDragging(delta=>
        {
            if(selected==null)return;
            if(action.SelectedItem is UrdfPropAction.Attach&&anchor.SelectedItem is UrdfPropAnchor hand&&hand is UrdfPropAnchor.LeftHand or UrdfPropAnchor.RightHand)
            {var inverse=preview.PropHandTransform(hand);inverse.Invert();delta=inverse.Transform(delta);keep.IsChecked=false;}
            else if(anchor.SelectedItem is UrdfPropAnchor.Prop && parentProp.SelectedItem is string parent && preview.PropRenderedTransform(parent) is Matrix3D parentWorld)
            {var room=preview.PropRoomTransform();room.Invert();parentWorld.Append(room);parentWorld.Invert();delta=parentWorld.Transform(delta);}
            loading=true;for(int i=0;i<3;i++){double v=Number(coordinates[i]);double next=v+(i==0?delta.X:i==1?delta.Y:delta.Z);coordinates[i].Text=next.ToString("0.####",CultureInfo.CurrentCulture);SetSliderValue(i,next);}loading=false;Changed();
        });
        instances.DisplayMemberPath="Id";
        RefreshList(Result.Props.FirstOrDefault());
        Closed+=(_,_)=>{preview.ResetTimelineProps();preview.SelectRenderer(UrdfRenderer.Wpf);};
    }
    internal void CaptureCheckImage(string file)
    {
        var visual=(FrameworkElement)Content;visual.Measure(new Size(Width-20,Height-40));visual.Arrange(new Rect(0,0,Width-20,Height-40));visual.UpdateLayout();
        if(currentFrame!=null)preview.FocusProp(currentFrame);
        preview.SelectRenderer(UrdfRenderer.Wpf);
        visual.UpdateLayout();
        var bitmap=new System.Windows.Media.Imaging.RenderTargetBitmap((int)visual.ActualWidth,(int)visual.ActualHeight,96,96,System.Windows.Media.PixelFormats.Pbgra32);
        bitmap.Render(visual);var encoder=new System.Windows.Media.Imaging.PngBitmapEncoder();encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bitmap));
        using var stream=File.Create(file);encoder.Save(stream);Close();
    }
    private string NextName(string baseName)
    {
        var all=preceding.SelectMany(c=>UrdfPropCommand.Read(c.TextValue).Props).Concat(Result.Props).Select(p=>p.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);
        int n=1;while(all.Contains(baseName+" "+n))n++;return baseName+" "+n;
    }
    private void RefreshList(UrdfPropCue cue){loading=true;instances.ItemsSource=null;instances.ItemsSource=Result.Props;instances.SelectedItem=cue;loading=false;LoadSelected(cue);}
    private void LoadSelected(UrdfPropCue cue)
    {
        selected=cue;loading=true;
        if(cue!=null)
        {
            name.Text=cue.Id;action.SelectedItem=cue.Action;anchor.SelectedItem=cue.Anchor;colour.Text=cue.Placement.Color??"";
            library.SelectedItem=library.Items.Cast<UrdfPropEntry>().FirstOrDefault(p=>p.ModelFile==cue.Placement.ModelFile);
            placementType.SelectedItem=cue.Placement.PlacementType??UrdfPropDefaults.Read(root,cue.Placement.ModelFile).PlacementType;
            floor.IsChecked=cue.Placement.KeepOnFloor??UrdfPropDefaults.Read(root,cue.Placement.ModelFile).KeepOnFloor;
            keep.IsChecked=cue.KeepWorldPosition;duration.Text=cue.TransitionSeconds.ToString(CultureInfo.CurrentCulture);
            double[] values=[cue.Placement.X,cue.Placement.Y,cue.Placement.Height,cue.Placement.Yaw,cue.Placement.Pitch,cue.Placement.Roll,cue.Placement.Scale];
            for(int i=0;i<7;i++){coordinates[i].Text=values[i].ToString(CultureInfo.CurrentCulture);SetSliderValue(i,values[i]);}
            LoadParentChoices();
        }
        loading=false;BuildFingers();Preview();
        if(currentFrame!=null)preview.FocusProp(currentFrame);
    }
    private static double Number(TextBox box)=>double.TryParse(box.Text,NumberStyles.Float,CultureInfo.CurrentCulture,out double value)&&double.IsFinite(value)?value:throw new InvalidDataException("Enter a valid number in each position field.");
    private void SaveSelected()
    {
        if(selected==null)return;
        var file=(library.SelectedItem as UrdfPropEntry)?.ModelFile??selected.Placement.ModelFile;
        string previousId=selected.Id;selected.Id=name.Text.Trim();
        if(!string.Equals(previousId,selected.Id,StringComparison.OrdinalIgnoreCase))
            foreach(var child in Result.Props.Where(p=>p.ParentId?.Equals(previousId,StringComparison.OrdinalIgnoreCase)==true))child.ParentId=selected.Id;
        selected.Action=(UrdfPropAction)(action.SelectedItem??UrdfPropAction.Place);selected.Anchor=(UrdfPropAnchor)(anchor.SelectedItem??UrdfPropAnchor.Scene);
        selected.Placement=new(file,Number(coordinates[0]),Number(coordinates[1]),Number(coordinates[2]),Number(coordinates[3]),Number(coordinates[4]),Number(coordinates[5]),Number(coordinates[6]))
        {PlacementType=(UrdfPropPlacementType)(placementType.SelectedItem??UrdfPropPlacementType.Movable),KeepOnFloor=floor.IsChecked==true,FloorContactZ=selected.Placement.FloorContactZ,
         Color=string.IsNullOrWhiteSpace(colour.Text)?null:"#"+colour.Text.Trim().TrimStart('#').ToUpperInvariant()};
        selected.ParentId=selected.Anchor==UrdfPropAnchor.Prop?parentProp.SelectedItem as string:null;
        selected.KeepWorldPosition=keep.IsChecked==true;selected.TransitionSeconds=Number(duration);selected.Validate(root);
        if(selected.Action==UrdfPropAction.Attach&&selected.Anchor is UrdfPropAnchor.LeftHand or UrdfPropAnchor.RightHand&&preview.CurrentModelScene!=null)preview.PropHandTransform(selected.Anchor);
    }
    private void Changed(){if(loading)return;try{SaveSelected();Preview();status.Text="Previewing this cue. Apply to timeline to keep your changes.";}catch(Exception ex){status.Text=ex.Message;}}
    private void Preview()
    {
        if(preview.CurrentModelScene==null)return;
        try
        {
            var commands=preceding.Append(new ServoCommand{Servo=ServoNames.URDFProp,OffsetSeconds=time,TextValue=Result.ToJson()});
            Matrix3D Hand(double stamp,UrdfPropAnchor hand)
            {
                if(Math.Abs(stamp-time)<1e-9)return preview.PropHandTransform(hand);
                return preview.SamplePropHand(hand,MainWindow.PropBodyRows(tracks,stamp),initialFrame,initialStage);
            }
            var frames=new UrdfPropTimeline(commands).At(time,Hand,preview.PropPlacement,preview.PropFloorTransform,preview.PropMagnet);
            preview.ApplyPropFrames(frames);currentFrame=frames.FirstOrDefault(f=>f.Id==selected?.Id);
            bool attach=selected?.Action==UrdfPropAction.Attach;
            keep.IsEnabled=attach;UpdatePlacementControls();duration.IsEnabled=selected?.Action is UrdfPropAction.Place or UrdfPropAction.Attach;

        }
        catch(Exception ex){status.Text=ex.Message;}
    }
    private void BuildFingers()
    {
        fingers.Children.Clear();fingerSliders.Clear();
        if(anchor.SelectedItem is not UrdfPropAnchor hand||hand is not (UrdfPropAnchor.LeftHand or UrdfPropAnchor.RightHand))return;
        var gang=hand==UrdfPropAnchor.LeftHand?ServoNames.B_OpenLeftHand:ServoNames.B_OpenRightHand;
        foreach(var control in BodyControlCatalog.HandMembers(gang))
        {
            var row=new StackPanel();row.Children.Add(new TextBlock{Text=AnimationNames.Words(control.Joint),Margin=new(0,5,0,0)});
            var slider=new Slider{Minimum=-100,Maximum=100,Value=editedFingers.GetValueOrDefault(control.Servo,preview.BodyPosition(control.Servo)),TickFrequency=1,IsSnapToTickEnabled=true,ToolTip="Native control value (-100 to 100)"};
            var value=new TextBlock{Text=slider.Value.ToString("0"),HorizontalAlignment=HorizontalAlignment.Right};
            slider.ValueChanged+=(_,_)=>{editedFingers[control.Servo]=slider.Value;preview.ApplyBodyControl(control.Servo,slider.Value);applyGrip.IsChecked=true;value.Text=slider.Value.ToString("0");Preview();};
            fingerSliders[control.Servo]=slider;row.Children.Add(slider);row.Children.Add(value);fingers.Children.Add(row);
        }
    }
    private void SaveGrip()
    {
        SaveSelected();if(selected?.Action!=UrdfPropAction.Attach||selected.Anchor is not (UrdfPropAnchor.LeftHand or UrdfPropAnchor.RightHand))throw new InvalidOperationException("Choose Attach and a hand before saving a grip.");
        var preset=new UrdfGripPreset{Name=selected.Id,Prop=selected.Clone(),Fingers=fingerSliders.ToDictionary(p=>p.Key,p=>p.Value.Value)};
        if(selected.KeepWorldPosition)
        {
            if(currentFrame==null)throw new InvalidOperationException("Preview the prop before saving a grip.");
            var local=currentFrame.Transform;var inverse=preview.PropHandTransform(selected.Anchor);inverse.Invert();local.Append(inverse);
            preset.Prop.Placement=UrdfPropTimeline.PlacementFromMatrix(selected.Placement,local);
        }
        preset.Prop.KeepWorldPosition=false;preset.Validate(root);
        string folder=Path.Combine(root,"LibraryProps","Grips");Directory.CreateDirectory(folder);
        var picker=new SaveFileDialog{Filter="Grip preset (*.json)|*.json",InitialDirectory=folder,FileName="Grip.json"};
        if(picker.ShowDialog(this)==true)File.WriteAllText(picker.FileName,JsonSerializer.Serialize(preset,UrdfPropCommand.Json));
    }
    private void LoadGrip()
    {
        if(selected==null)throw new InvalidOperationException("Select a prop first.");
        var picker=new OpenFileDialog{Filter="Grip preset (*.json)|*.json",InitialDirectory=Path.Combine(root,"LibraryProps","Grips")};
        if(picker.ShowDialog(this)!=true)return;
        var preset=JsonSerializer.Deserialize<UrdfGripPreset>(File.ReadAllText(picker.FileName),UrdfPropCommand.Json)??throw new InvalidDataException("Invalid grip preset.");preset.Validate(root);
        string id=selected.Id,colourNow=selected.Placement.Color;int index=Result.Props.IndexOf(selected);selected=preset.Prop.Clone();selected.Id=id;
        // A grip keeps the prop's own colour (a red marker stays red in a grip saved with a blue one).
        if(colourNow!=null)selected.Placement=selected.Placement with{Color=colourNow};
        Result.Props[index]=selected;
        foreach(var pair in preset.Fingers){editedFingers[pair.Key]=pair.Value;preview.ApplyBodyControl(pair.Key,pair.Value);}applyGrip.IsChecked=true;RefreshList(selected);
    }
    private void Button(Panel panel,string title,Action click)
    {
        var button=new Button{Content=title,Padding=new(9,5,9,5),Margin=new(3)};panel.Children.Add(button);
        button.Click+=(_,_)=>{try{click();}catch(Exception ex){status.Text=ex.Message;}};
    }
    private sealed class ChoiceWords : System.Windows.Data.IValueConverter
    {
        public object Convert(object value,Type targetType,object parameter,CultureInfo culture)=>value is UrdfPropAnchor.Prop?"Parent prop":AnimationNames.Words(value?.ToString()??"");
        public object ConvertBack(object value,Type targetType,object parameter,CultureInfo culture)=>throw new NotSupportedException();
    }
    private static void Label(Panel panel,string text)=>panel.Children.Add(new TextBlock{Text=text,FontWeight=FontWeights.SemiBold,Margin=new(0,10,0,5)});
    private static void Field(Panel panel,string title,UIElement value){Label(panel,title);panel.Children.Add(value);}
}
