#nullable disable
using System.Windows.Media.Media3D;

namespace ServoAnimator;

internal sealed record UrdfPropFrame(string Id, UrdfPropPlacement Placement, Matrix3D Transform);

/// <summary>Replays prop ownership from authored cues, independent of playback history.</summary>
internal sealed class UrdfPropTimeline
{
    private readonly (double Time, UrdfPropCue Cue)[] cues;
    internal UrdfPropTimeline(IEnumerable<ServoCommand> commands)
        : this(commands.Where(c=>c.Servo==ServoNames.URDFProp&&!c.Disable)
            .SelectMany(c=>UrdfPropCommand.Read(c.TextValue).Props.Select(p=>(Time:c.OffsetSeconds,Cue:p)))) { }
    internal UrdfPropTimeline(IEnumerable<(double Time,UrdfPropCue Cue)> source)
    {
        cues = source.OrderBy(c=>c.Time).GroupBy(c=>c.Time).SelectMany(group=>
            {
                var remaining=group.ToList();var sorted=new List<(double Time,UrdfPropCue Cue)>();
                while(remaining.Count>0)
                {
                    int index=remaining.FindIndex(c=>c.Cue.Anchor!=UrdfPropAnchor.Prop||!remaining.Any(p=>p.Cue.Id.Equals(c.Cue.ParentId,StringComparison.OrdinalIgnoreCase)));
                    if(index<0)throw new System.IO.InvalidDataException("Prop parent relationships cannot contain a cycle.");
                    sorted.Add(remaining[index]);remaining.RemoveAt(index);
                }
                return sorted;
            }).ToArray();
    }
    /// <summary>True when any cue uses a whiteboard marker (a prop with a &lt;marker/&gt; element).</summary>
    internal bool HasMarkers(string root) => cues.Any(c => { try { return UrdfWhiteboardMarkers.Marker(c.Cue.Placement.Resolve(root)) != null; } catch (Exception ex) when (ex is System.IO.IOException or System.IO.InvalidDataException) { return false; } });
    private sealed class State
    {
        public UrdfPropPlacement Placement;
        public Matrix3D Local, From;
        public UrdfPropAnchor Anchor;
        public string ParentId;
        public bool Visible = true;
        public double Start, Duration;
    }
    internal IReadOnlyList<UrdfPropFrame> At(double time, Func<double, UrdfPropAnchor, Matrix3D> hand,
        Func<UrdfPropPlacement, Matrix3D> place, Func<UrdfPropPlacement, Matrix3D, Matrix3D> floor = null,
        Func<UrdfPropPlacement, Matrix3D, IEnumerable<(UrdfPropPlacement Placement, Matrix3D Transform)>, Matrix3D> magnet = null)
    {
        var states = new Dictionary<string, State>(StringComparer.OrdinalIgnoreCase);
        Matrix3D World(State state, double t,int depth=0)
        {
            if(depth>states.Count)throw new System.IO.InvalidDataException("Prop parent relationships cannot contain a cycle.");
            var local = state.Local;
            if (state.Duration > 0 && t < state.Start + state.Duration)
                local = Interpolate(state.From, local, Math.Clamp((t - state.Start) / state.Duration, 0, 1));
            if(state.Anchor==UrdfPropAnchor.Prop)
            {
                if(!states.TryGetValue(state.ParentId??"",out var parent))throw new System.IO.InvalidDataException("Place parent prop '"+state.ParentId+"' before attaching a child.");
                local.Append(World(parent,t,depth+1));
            }
            else if (state.Anchor != UrdfPropAnchor.Scene) local.Append(hand(t, state.Anchor));
            return local;
        }
        // A magnetic prop (a whiteboard marker) placed or let go next to a writing surface sticks to it.
        Matrix3D Stick(string id, State state, Matrix3D local, double stamp) => magnet == null ? local :
            magnet(state.Placement, local, states.Where(p => !p.Key.Equals(id, StringComparison.OrdinalIgnoreCase) && p.Value.Visible).Select(p => (p.Value.Placement, World(p.Value, stamp))));
        foreach (var (stamp, cue) in cues)
        {
            if (stamp > time + 1e-9) break;
            if (!states.TryGetValue(cue.Id, out var state))
            {
                state = new() { Placement = cue.Placement, Local = place(cue.Placement) };
                states[cue.Id] = state;
            }
            switch (cue.Action)
            {
                case UrdfPropAction.Place:
                    var from = World(state, stamp);
                    state.Placement = cue.Placement;
                    if(cue.Anchor==UrdfPropAnchor.Prop)
                    {
                        if(!states.TryGetValue(cue.ParentId,out var parent))throw new System.IO.InvalidDataException("Place parent prop '"+cue.ParentId+"' first.");
                        var inverse=World(parent,stamp);inverse.Invert();from.Append(inverse);
                        state.Local=LocalPlacement(cue.Placement);
                    }
                    else state.Local=Stick(cue.Id,state,place(cue.Placement),stamp);
                    state.From=from;state.ParentId=cue.Anchor==UrdfPropAnchor.Prop?cue.ParentId:null;
                    state.Anchor = cue.Anchor==UrdfPropAnchor.Prop?UrdfPropAnchor.Prop:UrdfPropAnchor.Scene; state.Start = stamp; state.Duration = cue.TransitionSeconds; state.Visible = true;
                    break;
                case UrdfPropAction.Attach:
                    Matrix3D target;
                    if(cue.Anchor==UrdfPropAnchor.Prop)
                    {
                        if(!states.TryGetValue(cue.ParentId,out var parent))throw new System.IO.InvalidDataException("Place parent prop '"+cue.ParentId+"' first.");
                        target=World(parent,stamp);
                    }
                    else target=hand(stamp,cue.Anchor);
                    var handInverse = target; handInverse.Invert();
                    var attachFrom = World(state, stamp); attachFrom.Append(handInverse);
                    var local = cue.KeepWorldPosition ? attachFrom : LocalPlacement(cue.Placement);
                    state.From = attachFrom; state.Local = local; state.Start = stamp; state.Anchor = cue.Anchor;
                    state.ParentId=cue.Anchor==UrdfPropAnchor.Prop?cue.ParentId:null;
                    state.Duration = cue.TransitionSeconds; state.Placement = cue.Placement; state.Visible = true;
                    break;
                case UrdfPropAction.Release:
                    state.Local = World(state, stamp); state.Anchor = UrdfPropAnchor.Scene; state.ParentId=null; state.Duration = 0;
                    if (cue.Placement.KeepOnFloor == true && floor != null) state.Local = floor(state.Placement, state.Local);
                    state.Local = Stick(cue.Id, state, state.Local, stamp);
                    break;
                case UrdfPropAction.Hide: state.Visible = false; break;
                case UrdfPropAction.Show: state.Visible = true; break;
            }
        }
        bool Visible(State state,int depth=0)
        {
            if(depth>states.Count)throw new System.IO.InvalidDataException("Prop parent relationships cannot contain a cycle.");
            return state.Visible&&(state.Anchor!=UrdfPropAnchor.Prop||(states.TryGetValue(state.ParentId??"",out var parent)&&Visible(parent,depth+1)));
        }
        return states.Where(p => Visible(p.Value)).Select(p => new UrdfPropFrame(p.Key, p.Value.Placement, World(p.Value, time))).ToArray();
    }
    internal static Matrix3D LocalPlacement(UrdfPropPlacement prop)
    {
        var matrix=Matrix3D.Identity;matrix.Scale(new(prop.Scale,prop.Scale,prop.Scale));
        matrix.Rotate(new Quaternion(new Vector3D(1,0,0),prop.Roll%360));
        matrix.Rotate(new Quaternion(new Vector3D(0,1,0),prop.Pitch%360));
        matrix.Rotate(new Quaternion(new Vector3D(0,0,1),prop.Yaw%360));
        matrix.Translate(new(prop.X,prop.Y,prop.Height));return matrix;
    }
    internal static UrdfPropPlacement PlacementFromMatrix(UrdfPropPlacement prop, Matrix3D m)
    {
        double scale=new Vector3D(m.M11,m.M12,m.M13).Length;
        double pitch=Math.Asin(Math.Clamp(-m.M13/scale,-1,1));
        double roll=Math.Abs(Math.Cos(pitch))>1e-8?Math.Atan2(m.M23,m.M33):0;
        double yaw=Math.Abs(Math.Cos(pitch))>1e-8?Math.Atan2(m.M12,m.M11):Math.Atan2(-m.M21,m.M22);
        return prop with {X=m.OffsetX,Y=m.OffsetY,Height=m.OffsetZ,Yaw=yaw*180/Math.PI,Pitch=pitch*180/Math.PI,Roll=roll*180/Math.PI,Scale=scale,KeepOnFloor=false};
    }
    // Smooth rotation through quaternion interpolation; all prop transforms use uniform scale.
    internal static Matrix3D Interpolate(Matrix3D a, Matrix3D b, double amount)
    {
        double Scale(Matrix3D m) => new Vector3D(m.M11, m.M12, m.M13).Length;
        Quaternion Rotation(Matrix3D m)
        {
            double scale = Scale(m); if (scale < 1e-12) return Quaternion.Identity;
            double x=m.M11/scale,y=m.M22/scale,z=m.M33/scale;
            double w=Math.Sqrt(Math.Max(0,1+x+y+z))/2;
            double qx=Math.CopySign(Math.Sqrt(Math.Max(0,1+x-y-z))/2,m.M23-m.M32);
            double qy=Math.CopySign(Math.Sqrt(Math.Max(0,1-x+y-z))/2,m.M31-m.M13);
            double qz=Math.CopySign(Math.Sqrt(Math.Max(0,1-x-y+z))/2,m.M12-m.M21);
            return new(qx,qy,qz,w);
        }
        double s=Scale(a)+(Scale(b)-Scale(a))*amount;
        var m=Matrix3D.Identity; m.Scale(new(s,s,s)); m.Rotate(Quaternion.Slerp(Rotation(a),Rotation(b),amount));
        m.Translate(new(a.OffsetX+(b.OffsetX-a.OffsetX)*amount,a.OffsetY+(b.OffsetY-a.OffsetY)*amount,a.OffsetZ+(b.OffsetZ-a.OffsetZ)*amount));return m;
    }
}
