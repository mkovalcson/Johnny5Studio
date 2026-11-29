using System.Windows.Media.Media3D;
namespace ServoAnimator;
public partial class MainWindow
{
    private void CheckPropParents(Action<bool,string> check,string root,RobotHeadView view,UrdfPropPlacement board,UrdfPropPlacement marker)
    {
        Matrix3D Place(UrdfPropPlacement p)=>UrdfStagePropModels.Placement(p).Value;
        Matrix3D Hand(double t,UrdfPropAnchor anchor){var m=Matrix3D.Identity;m.Rotate(new Quaternion(new(0,0,1),t*20));m.Translate(new(t,1,2));return m;}
        ServoCommand Command(double time,params UrdfPropCue[] props)=>new(){Servo=ServoNames.URDFProp,OffsetSeconds=time,TextValue=new UrdfPropCommand{Props=props.ToList()}.ToJson()};
        var parent=new UrdfPropCue{Id="Whiteboard",Placement=board with{X=2,Y=3,Yaw=0,Pitch=0,Roll=0,Height=0}};
        var child=new UrdfPropCue{Id="Marker",Anchor=UrdfPropAnchor.Prop,ParentId=parent.Id,Placement=marker with{X=.1,Y=.4,Height=1,KeepOnFloor=false}};
        var moved=parent.Clone();moved.Placement=moved.Placement with{X=5,Y=6,Yaw=90};
        var pickup=child.Clone();pickup.Action=UrdfPropAction.Attach;pickup.Anchor=UrdfPropAnchor.RightHand;pickup.ParentId=null;pickup.KeepWorldPosition=true;
        var again=parent.Clone();again.Placement=again.Placement with{X=12,Y=15,Yaw=-60};
        var cues=new[]{Command(0,child,parent),Command(1,moved),Command(2,pickup),Command(3,again)};
        var timeline=new UrdfPropTimeline(cues);var initial=timeline.At(0,Hand,Place);
        var expected=Place(child.Placement);expected.Append(Place(parent.Placement));
        check(Near(initial.Single(f=>f.Id=="Marker").Transform,expected),"A child prop is placed relative to its parent, regardless of cue order.");
        expected=Place(child.Placement);expected.Append(Place(moved.Placement));
        check(Near(timeline.At(1,Hand,Place).Single(f=>f.Id=="Marker").Transform,expected),"Moving or rotating a whiteboard carries its marker with it.");
        check(Near(timeline.At(2,Hand,Place).Single(f=>f.Id=="Marker").Transform,expected),"Picking up a parented marker keeps its world position without a jump.");
        var local=expected;var inverse=Hand(2,UrdfPropAnchor.RightHand);inverse.Invert();local.Append(inverse);local.Append(Hand(4,UrdfPropAnchor.RightHand));
        check(Near(timeline.At(4,Hand,Place).Single(f=>f.Id=="Marker").Transform,local),"After pickup the marker follows the hand and no longer follows the board.");
        check(Near(timeline.At(1,Hand,Place).Single(f=>f.Id=="Marker").Transform,expected),"Seeking backward restores the marker's parent relationship deterministically.");
        check(UrdfPropCommand.Read(Command(0,child,parent).TextValue).Props[0].ParentId=="Whiteboard","Prop parent IDs survive command serialization.");
        var hidden=parent.Clone();hidden.Action=UrdfPropAction.Hide;
        check(new UrdfPropTimeline(new[]{Command(0,parent,child),Command(1,hidden)}).At(1,Hand,Place).Count==0,"Hiding a parent also hides its still-attached children.");
        bool cycle=false;try{var a=child.Clone();a.Id="A";a.ParentId="B";var b=child.Clone();b.Id="B";b.ParentId="A";_=new UrdfPropTimeline(new[]{Command(0,a,b)});}catch(System.IO.InvalidDataException){cycle=true;}
        check(cycle,"Cyclic prop parenting is rejected.");
        var editorCommand=new UrdfPropCommand{Props=[parent,child]};
        var form=new UrdfPropEditorWindow(editorCommand,root,view,Array.Empty<ServoCommand>(),0);
        form.CheckPlacementPreview(check);
        form.CaptureCheckImage(System.IO.Path.Combine(System.IO.Path.GetTempPath(),"J5-Floor-Prop-Sliders.png"));
    }
}
