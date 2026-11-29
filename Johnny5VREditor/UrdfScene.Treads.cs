using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Windows.Media.Media3D;

namespace ServoAnimator;

internal sealed partial class UrdfScene
{
    private sealed class TreadLayer
    {
        internal GeometryModel3D Visual;
        internal MeshGeometry3D[] Frames, DisplayFrames;
        internal string[] FrameFiles;
        internal int Index = -1;
    }
    private sealed record TreadRotor(Matrix3D OriginalToWorld, Matrix3D WorldToLink,
        MatrixTransform3D Transform, Vector3D Axis, Point3D Centre, double DegreesPerPhase);
    private sealed class TreadSide
    {
        internal readonly List<TreadLayer> Layers = new();
        internal readonly List<TreadRotor> Rotors = new();
        internal double LastDistance = double.NaN;
    }
    private TreadSide _treadLeft, _treadRight;
    private int _treadPhases;
    private double _treadStep;
    internal double TreadGauge { get; private set; } = .42;

    private Matrix3D TreadLinkWorld(string name)
    {
        var result = Matrix3D.Identity;
        while (true)
        {
            if (_links.TryGetValue(name, out var link)) result.Append(link.Transform.Value);
            if (!_parentJointByChild.TryGetValue(name, out var joint)) break;
            result.Append(joint.Node.Transform.Value); name = joint.ParentLink;
        }
        return result;
    }
    private bool _treadFramesPending;

    private void InitializeTreads(bool deferFrames)
    {
        string path = Path.Combine(_baseDirectory, "Meshes", "Body", "Treads", "tread_animation.json");
        if (!File.Exists(path)) return;
        try
        {
            using var json = JsonDocument.Parse(File.ReadAllText(path));
            var root = json.RootElement;
            int phases = root.GetProperty("phases").GetInt32();
            double step = root.GetProperty("phaseStep_m").GetDouble();
            if (phases < 2 || phases > 240 || !double.IsFinite(step) || step <= 0) return;
            var sides = root.GetProperty("sides");
            TreadSide ReadSide(string name)
            {
                var side = new TreadSide();
                if (!sides.TryGetProperty(name, out var definition)) return side;
                foreach (var layer in definition.GetProperty("layers").EnumerateArray())
                {
                    try
                    {
                        string link = layer.GetProperty("urdfLink").GetString(), visualName = layer.GetProperty("urdfVisual").GetString();
                        if (!_visuals.TryGetValue(visualName, out var visual) || !_linkVisuals.TryGetValue(link, out var visuals) || !visuals.Contains(visual))
                            throw new InvalidDataException("Missing tread visual: " + visualName);
                        var files = layer.GetProperty("frames").EnumerateArray().Select(p => p.GetString()).ToArray();
                        if (files.Length != phases) throw new InvalidDataException("Incorrect tread frame count.");
                        var paths = files.Select(file =>
                        {
                            string full = Path.GetFullPath(Path.Combine(_baseDirectory, file));
                            if (!ConfigPathService.IsWithin(_baseDirectory, full)) throw new InvalidDataException("Tread frame must be inside its model folder.");
                            return full;
                        }).ToArray();
                        side.Layers.Add(new TreadLayer
                        {
                            Visual = visual, FrameFiles = paths,
                            Frames = deferFrames ? null : ReadTreadFrames(paths)
                        });
                    }
                    catch (Exception ex) { Debug.WriteLine("Tread layer skipped: " + ex.Message); }
                }
                if (definition.TryGetProperty("rotators", out var rotators))
                    foreach (var rotor in rotators.EnumerateArray())
                    {
                        var a = rotor.GetProperty("axisWorld").EnumerateArray().Select(n => n.GetDouble()).ToArray();
                        var c = rotor.GetProperty("centreWorld").EnumerateArray().Select(n => n.GetDouble()).ToArray();
                        double degrees = rotor.GetProperty("degreesPerPhase").GetDouble();
                        if (a.Length != 3 || c.Length != 3 || a.Concat(c).Any(n => !double.IsFinite(n)) || !double.IsFinite(degrees)) continue;
                        var axis = new Vector3D(a[0], a[1], a[2]); if (axis.Length < 1e-9) continue; axis.Normalize();
                        foreach (var linkName in rotor.GetProperty("urdfLinks").EnumerateArray().Select(n => n.GetString()))
                        {
                            if (!_linkVisuals.TryGetValue(linkName, out var visuals)) { Debug.WriteLine("Tread rotor link missing: " + linkName); continue; }
                            var world = TreadLinkWorld(linkName); if (!world.HasInverse) continue;
                            var inverse = world; inverse.Invert();
                            foreach (var visual in visuals)
                            {
                                var original = visual.Transform.Value; original.Append(world);
                                // Capture first; install only after the complete manifest was parsed.
                                var transform = new MatrixTransform3D(visual.Transform.Value);
                                side.Rotors.Add(new TreadRotor(original, inverse, transform, axis, new Point3D(c[0], c[1], c[2]), degrees));
                                _pendingTreadTransforms.Add((visual, transform));
                            }
                        }
                    }
                return side;
            }
            _pendingTreadTransforms.Clear();
            var left = ReadSide("left"); var right = ReadSide("right");
            // Tread centre lines, rather than the outer hub caps, determine turn travel.
            if (TryTransformLinkPoint("body_track_front_roller_left_link", new Point3D(), out var l) &&
                TryTransformLinkPoint("body_track_front_roller_right_link", new Point3D(), out var r))
            { double gauge = (l - r).Length; if (double.IsFinite(gauge) && gauge > .01) TreadGauge = gauge; }
            foreach (var item in _pendingTreadTransforms) item.Visual.Transform = item.Transform;
            foreach (var layer in left.Layers.Concat(right.Layers))
            {
                if (layer.Frames != null) EnableTreadLayer(layer);
            }
            _treadFramesPending = deferFrames && left.Layers.Concat(right.Layers).Any();
            _treadPhases = phases; _treadStep = step; _treadLeft = left; _treadRight = right;
            RefreshDisplayTreadFrames();
            SetTreadTravel(0, 0);
        }
        catch (Exception ex) { Debug.WriteLine("Tread animation unavailable: " + ex.Message); }
        finally { _pendingTreadTransforms.Clear(); }
    }
    private readonly List<(GeometryModel3D Visual, MatrixTransform3D Transform)> _pendingTreadTransforms = new();

    // For the VR player, which picks the belt frame itself on every headset frame (see
    // Johnny5.VrBridge.VrTreads). Frames are the meshes the belt shows, weathering included.
    internal (double Step, double Left, double Right, (GeometryModel3D Visual, bool Left, MeshGeometry3D[] Frames)[] Layers)? VrTreadState()
    {
        if (_treadLeft == null || _treadRight == null || _treadPhases < 2) return null;
        // Keep the authored static belts visible until all deferred animation meshes exist.
        if (_treadLeft.Layers.Concat(_treadRight.Layers).Any(layer => layer.Frames == null)) return null;
        static double Travel(TreadSide side) => double.IsFinite(side.LastDistance) ? side.LastDistance : 0;
        var layers = _treadLeft.Layers.Select(l => (l.Visual, true, l.Frames.Select(WeatheredTreadFrame).ToArray()))
            .Concat(_treadRight.Layers.Select(l => (l.Visual, false, l.Frames.Select(WeatheredTreadFrame).ToArray()))).ToArray();
        return layers.Length == 0 ? null : (_treadStep, Travel(_treadLeft), Travel(_treadRight), layers);
    }

    private static MeshGeometry3D[] ReadTreadFrames(string[] files)
    {
        return files.Select(path =>
        {
            var mesh = PrimitiveMeshes.Stl(path, new Vector3D(1, 1, 1));
            if (!mesh.IsFrozen) mesh.Freeze();
            return mesh;
        }).ToArray();
    }

    private void EnableTreadLayer(TreadLayer layer)
    {
        // Animated meshes include the complete surface.
        for (int i = 0; i < layer.Frames.Length; i++)
            TrackSurfaceNormalSource(layer.Frames[i], layer.FrameFiles[i], "1 1 1");
        _curvedBodySurfaces.Remove(layer.Visual);
        if (_openBackVisuals.TryGetValue(layer.Visual, out var back))
        {
            _curvedBodySurfaces.Remove(back);
            back.Geometry = null;
        }
        layer.Visual.BackMaterial = layer.Visual.Material;
        _originalMaterials[layer.Visual] = (layer.Visual.Material, layer.Visual.BackMaterial);
    }

    internal async Task LoadDeferredTreadsAsync(CancellationToken token)
    {
        if (_treadLeft == null) return;
        var layers = _treadLeft.Layers.Concat(_treadRight.Layers).Where(l => l.Frames == null).ToArray();
        if (layers.Length == 0) return;
        var paths = layers.Select(layer => layer.FrameFiles).ToArray();
        var frames = await Task.Run(() => paths.Select(files =>
        {
            token.ThrowIfCancellationRequested();
            try { return ReadTreadFrames(files); }
            catch (Exception ex) { Debug.WriteLine("Tread layer skipped: " + ex.Message); return null; }
        }).ToArray(), token);
        token.ThrowIfCancellationRequested();
        for (int i = 0; i < layers.Length; i++)
        {
            if (frames[i] == null) continue;
            layers[i].Frames = frames[i];
            EnableTreadLayer(layers[i]);
        }
        RefreshDisplayTreadFrames();
        _treadFramesPending = false;
        _weatheringSnapshot = null;
        double left = _treadLeft.LastDistance, right = _treadRight.LastDistance;
        _treadLeft.LastDistance = _treadRight.LastDistance = double.NaN;
        SetTreadTravel(left, right);
    }

    private void RefreshDisplayTreadFrames()
    {
        if (_treadLeft == null) return;
        foreach (var layer in _treadLeft.Layers.Concat(_treadRight.Layers))
        {
            if (layer.Frames == null) continue;
            layer.DisplayFrames = layer.Frames.Select(frame => BodySurfaceGeometry(WeatheredTreadFrame(frame))).ToArray();
            if (layer.Index >= 0) layer.Visual.Geometry = layer.DisplayFrames[layer.Index];
        }
    }

    internal void SetTreadTravel(double leftForwardMetres, double rightForwardMetres)
    {
        if (_treadLeft == null || !double.IsFinite(leftForwardMetres) || !double.IsFinite(rightForwardMetres)) return;
        void Apply(TreadSide side, double forward)
        {
            if (side.LastDistance == forward) return;
            side.LastDistance = forward;
            double phase = -forward / _treadStep; // Manifest increasing phases drive backwards.
            int index = (int)((Math.Floor(phase) % _treadPhases + _treadPhases) % _treadPhases);
            foreach (var layer in side.Layers)
                if (layer.DisplayFrames != null && layer.Index != index)
                {
                    layer.Visual.Geometry = layer.DisplayFrames[index];
                    layer.Index = index;
                }
            foreach (var rotor in side.Rotors)
            {
                var matrix = rotor.OriginalToWorld;
                matrix.RotateAt(new Quaternion(rotor.Axis, phase * rotor.DegreesPerPhase % 360), rotor.Centre);
                matrix.Append(rotor.WorldToLink); rotor.Transform.Matrix = matrix;
            }
        }
        Apply(_treadLeft, leftForwardMetres); Apply(_treadRight, rightForwardMetres);
    }
}

