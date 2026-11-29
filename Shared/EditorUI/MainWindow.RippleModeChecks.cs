namespace ServoAnimator;
public partial class MainWindow
{
    private void CheckRippleModes(Action<bool,string> check)
    {
        var original = _doc.Clone();
        original.HiddenCommandGroups.UnionWith(_doc.HiddenCommandGroups);
        var fixture = new AnimationDocument
        {
            CommandGroupNumbers = new() { ["left"]=1, ["right"]=2, ["hidden"]=3 },
            CommandGroupNames = new() { ["left"]="Arm take", ["right"]="Other take", ["hidden"]="Hidden take" },
            CommandGroupTimelines = new() { "left", "right", "hidden" },
            HiddenCommandGroups = { "hidden" },
            Commands = new() {
                new() { Servo=ServoNames.NeckTurn, OffsetSeconds=1, NumericValue=20, GroupId="left" },
                new() { Servo=ServoNames.NeckTurn, OffsetSeconds=3, NumericValue=30, GroupId="left" },
                new() { Servo=ServoNames.Whip_Antenna_Rotate, OffsetSeconds=1, NumericValue=-10, GroupId="right" },
                new() { Servo=ServoNames.Whip_Antenna_Rotate, OffsetSeconds=4, NumericValue=10, GroupId="right" },
                new() { Servo=ServoNames.B_WristRollRight, OffsetSeconds=.25, NumericValue=5 },
                new() { Servo=ServoNames.B_ElbowRight, OffsetSeconds=5, NumericValue=50 },
                new() { Servo=ServoNames.B_ElbowLeft, OffsetSeconds=6, NumericValue=60, GroupId="hidden" }
            }
        };
        void Reset(int mode)
        {
            _selectedTimelineCommands.Clear(); _doc=fixture.Clone();
            _doc.HiddenCommandGroups.UnionWith(fixture.HiddenCommandGroups); RefreshMarkers();
            Waveform.Duration=10; RippleTimeline.SelectedIndex=mode;
            SetGroupEdit("left"); SelectGroupCommandList("left",1,false);
        }
        double Time(ServoNames servo,int value) => _doc.Commands.Single(c=>c.Servo==servo && c.NumericValue==value).OffsetSeconds;
        string Snapshot() => string.Join("|",_doc.Commands.OrderBy(c=>c.OffsetSeconds).ThenBy(c=>c.Servo)
            .Select(c=>$"{c.Servo}:{c.NumericValue}:{c.GroupId}:{c.OffsetSeconds}"));
        try
        {
            check(RippleTimeline.Items.Cast<System.Windows.Controls.ComboBoxItem>().Select(i=>(string)i.Content)
                .SequenceEqual(new[]{"No Ripple","Group Ripple","Sequence Ripple"}),"The timeline offers the three explicit ripple modes.");
            Reset(0);
            check(TimelineDragTargets(1).Count==1,"No Ripple moves only the selected list while editing a group.");
            MoveSelectedCommandMarkers(-.5,1);
            check(Time(ServoNames.NeckTurn,20)==.5 && Time(ServoNames.NeckTurn,30)==3 && Time(ServoNames.B_ElbowLeft,60)==6,
                "No Ripple leaves later group and sequence commands in place.");

            Reset(1);
            check(GroupEditScopeAt(1,null)=="left" && TimelineDragTargets(1).Count==2,
                "Group Ripple includes later lists in the selected group only.");
            SelectGroupCommandList("left",3,false); MoveSelectedCommandMarkers(.5,3);
            check(Time(ServoNames.NeckTurn,30)==3.5 && Time(ServoNames.B_ElbowRight,50)==5 && Time(ServoNames.Whip_Antenna_Rotate,10)==4,
                "Group Ripple never expands to the sequence at the group's final point.");

            Reset(2);
            check(TimelineDragTargets(1).Count==5 && TimelineDragTargets(1).Any(c=>c.GroupId=="hidden"),
                "Sequence Ripple from an interior group point includes all later commands, including hidden groups.");
            Waveform.PreviewSelectedMarkerMove(-.5,1);
            check(_previewDragCommands.SetEquals(TimelineDragTargets(1)) && Waveform.SelectedMarkerMoveOffset==-.5,
                "The drag preview uses the same explicit ripple scope as the committed move.");
            Waveform.CancelSelectedMarkerMove(); string before=Snapshot();
            MoveSelectedCommandMarkers(-.5,1);
            check(Time(ServoNames.NeckTurn,20)==.5 && Time(ServoNames.NeckTurn,30)==2.5 && Time(ServoNames.Whip_Antenna_Rotate,10)==3.5 &&
                Time(ServoNames.B_ElbowRight,50)==4.5 && Time(ServoNames.B_ElbowLeft,60)==5.5 &&
                Time(ServoNames.B_WristRollRight,5)==.25 && Time(ServoNames.Whip_Antenna_Rotate,-10)==1,
                "Sequence Ripple shifts the selected point and later commands left, preserving earlier and unselected simultaneous points.");
            UndoSteps(1);
            check(Snapshot()==before && _doc.HiddenCommandGroups.Contains("hidden"),"A sequence ripple move undoes in one step without changing group membership or visibility.");

            Reset(2); MoveSelectedCommandMarkers(.5,1);
            check(Time(ServoNames.NeckTurn,20)==1.5 && Time(ServoNames.B_ElbowLeft,60)==6.5,
                "Sequence Ripple also moves downstream commands to the right.");

            Reset(2); SetGroupEdit(null); SelectNamedGroup("left");
            Waveform.PreviewSelectedMarkerMove(-.5);
            check(_previewDragCommands.SetEquals(TimelineDragTargets(null)) && _previewDragCommands.Count==5,
                "Whole-group drag previews ripple from the first selected command.");
            check(_namedGroupTracks[0].PreviewOffset(_doc.Commands.Single(c=>c.Servo==ServoNames.Whip_Antenna_Rotate && c.NumericValue==10))==-.5,
                "Other group strips preview their downstream movement during a whole-group sequence ripple.");
            Waveform.CancelSelectedMarkerMove(); MoveSelectedCommandMarkers(-.5,null);
            check(Time(ServoNames.NeckTurn,20)==.5 && Time(ServoNames.NeckTurn,30)==2.5 && Time(ServoNames.B_ElbowLeft,60)==5.5,
                "Whole-group moves honor Sequence Ripple consistently with their preview.");

            Reset(1); SetGroupEdit(null); SelectCommandMarkers(new[]{5d},-1,false,true);
            check(TimelineDragTargets(5).Count==1,"Group Ripple on an ungrouped command does not move unrelated commands.");
        }
        finally
        {
            Waveform.CancelSelectedMarkerMove(); _selectedTimelineCommands.Clear(); _doc=original;
            RippleTimeline.SelectedIndex=0; SetGroupEdit(null); RefreshMarkers();
        }
    }
}
