using System.IO;
using System.Windows.Media.Media3D;
using ServoAnimator;

/// <summary>The detailed Matrix Construct backdrop (MatrixConstruct_detailed.urdf): both wingback
/// chairs and the console television load through the editor's URDF loader, stand on the floor
/// where the primitive props stood, and nothing else in the backdrop changed. Run from the
/// workspace root.</summary>
internal static partial class Program
{
    private static void MatrixChairChecks()
    {
        var app = new App(); app.InitializeComponent(); DisableTestStartup(app);
        string folder = Path.GetFullPath("Config/Models/Scenery/MatrixConstruct");
        string detailedFile = Path.Combine(folder, "MatrixConstruct_detailed.urdf");
        Check(File.Exists(detailedFile), "MatrixConstruct_detailed.urdf exists");
        string text = File.ReadAllText(detailedFile);
        Check(!text.Contains("backdrop_chair_left_base") && !text.Contains("backdrop_chair_right_base"),
              "The primitive chairs are gone from the detailed backdrop");
        Check(!text.Contains("backdrop_tv_cabinet_link") && !text.Contains("backdrop_tv_antenna"),
              "The primitive TV is gone from the detailed backdrop");

        var detailed = Visuals(UrdfScene.Load(detailedFile, optimizeExterior: false));
        var original = Visuals(UrdfScene.Load(Path.Combine(folder, "MatrixConstruct_backdrop.urdf"), optimizeExterior: false));

        const double floor = -1.078381;
        foreach (var (name, x, y) in new[] { ("left", -9.38, 1.55), ("right", -9.38, -1.55) })
        {
            bool Near(Rect3D b) => Math.Abs(b.X + b.SizeX / 2 - x) < 0.6 && Math.Abs(b.Y + b.SizeY / 2 - y) < 0.6 && b.Z < floor + 1.4;
            var parts = detailed.Where(v => Near(v.Bounds)).ToList();
            int triangles = parts.Sum(v => v.Triangles);
            Check(parts.Count >= 5 && triangles > 80000, $"The {name} chair loads its meshes ({parts.Count} visuals, {triangles} triangles)");
            var box = parts.Select(v => v.Bounds).Aggregate(Rect3D.Union);
            Check(Math.Abs(box.Z - floor) < 0.01, $"The {name} chair stands on the floor (bottom {box.Z:F3} m)");
            Check(Math.Abs(box.SizeZ - 1.27) < 0.05, $"The {name} chair is about 1.27 m tall ({box.SizeZ:F3} m)");
            Check(Math.Abs(box.X + box.SizeX / 2 - x) < 0.25 && Math.Abs(box.Y + box.SizeY / 2 - y) < 0.25,
                  $"The {name} chair stands where the primitive chair stood (centre {box.X + box.SizeX / 2:F2}, {box.Y + box.SizeY / 2:F2})");
            // The chair is turned about 129 degrees, so its world-aligned box is wider than the chair (0.9 m square).
            Check(box.SizeX < 1.35 && box.SizeY < 1.35, $"The {name} chair keeps a chair-sized footprint ({box.SizeX:F2} x {box.SizeY:F2} m world box)");
            var old = original.Where(v => Near(v.Bounds)).ToList();
            Check(old.Count > 0 && old.All(v => v.Triangles < 2000), $"The original backdrop still has its primitive {name} chair");
        }

        // The console television, where the primitive TV stood, facing the chairs (+X).
        const double tvX = -10.905;
        bool NearTv(Rect3D b) => Math.Abs(b.X + b.SizeX / 2 - tvX) < 0.5 && Math.Abs(b.Y + b.SizeY / 2) < 0.6 && b.Z < floor + 1.8
                                 && b.SizeX < 1.2 && b.SizeY < 1.2 && b.SizeZ < 1.6;    // not the room's walls behind it
        var tvParts = detailed.Where(v => NearTv(v.Bounds)).ToList();
        int tvTriangles = tvParts.Sum(v => v.Triangles);
        Check(tvParts.Count >= 10 && tvTriangles > 25000, $"The television loads its meshes ({tvParts.Count} visuals, {tvTriangles} triangles)");
        var tvBox = tvParts.Select(v => v.Bounds).Aggregate(Rect3D.Union);
        Check(Math.Abs(tvBox.Z - floor) < 0.01, $"The television stands on the floor (bottom {tvBox.Z:F3} m)");
        // Built at 0.66 x 0.50 x 0.88 m and scaled 20%; the rabbit-ear rods reach to about 1.68 m.
        Check(Math.Abs(tvBox.SizeZ - 1.68) < 0.05, $"The television with its antenna is about 1.68 m tall ({tvBox.SizeZ:F3} m)");
        var cabinet = tvParts.Where(v => v.Bounds.Z + v.Bounds.SizeZ < floor + 1.07).Select(v => v.Bounds).Aggregate(Rect3D.Union);
        Check(Math.Abs(cabinet.Z + cabinet.SizeZ - floor - 1.056) < 0.01, $"The cabinet top is 1.056 m above the floor ({cabinet.Z + cabinet.SizeZ - floor:F3} m)");
        Check(Math.Abs(tvBox.Y + tvBox.SizeY / 2) < 0.02 && Math.Abs(cabinet.SizeY - 0.80) < 0.02,
              $"The television is centred between the chairs and its cabinet is 0.80 m wide ({cabinet.SizeY:F3} m)");
        double front = cabinet.X + cabinet.SizeX - tvX, rear = tvX - cabinet.X;
        Check(front > rear && Math.Abs(rear - 0.30) < 0.01, $"The television's knobs face the chairs (front {front:F3} m, rear {rear:F3} m from its centre)");
        // The antenna shares the chrome and dark-trim meshes with the knobs, so look for meshes that rise above the top.
        Check(tvParts.Count(v => v.Bounds.Z + v.Bounds.SizeZ > floor + 1.1) >= 2, "The antenna (chrome rods, dark base and loop) rises from the cabinet top");
        Check(original.Where(v => NearTv(v.Bounds)).All(v => v.Triangles < 2000), "The original backdrop still has its primitive TV");

        // Everything away from the chairs and the television is identical.
        bool AwayFromChairs(Rect3D b) => (Math.Abs(b.X + b.SizeX / 2 + 9.38) > 0.6 || Math.Abs(Math.Abs(b.Y + b.SizeY / 2) - 1.55) > 0.6 || b.Z > floor + 1.4)
                                         && !NearTv(b);
        var restNew = detailed.Where(v => AwayFromChairs(v.Bounds)).Select(v => (v.Triangles, Math.Round(v.Bounds.X, 4), Math.Round(v.Bounds.Y, 4), Math.Round(v.Bounds.Z, 4))).OrderBy(v => v).ToList();
        var restOld = original.Where(v => AwayFromChairs(v.Bounds)).Select(v => (v.Triangles, Math.Round(v.Bounds.X, 4), Math.Round(v.Bounds.Y, 4), Math.Round(v.Bounds.Z, 4))).OrderBy(v => v).ToList();
        Check(restNew.SequenceEqual(restOld), $"The rest of the backdrop is unchanged ({restNew.Count} visuals)");
    }

    private static List<(Rect3D Bounds, int Triangles)> Visuals(UrdfScene scene)
    {
        var result = new List<(Rect3D, int)>();
        void Walk(Model3D model, Transform3D parent)
        {
            var group = new Transform3DGroup();
            if (model.Transform != null) group.Children.Add(model.Transform);
            group.Children.Add(parent);
            if (model is Model3DGroup g)
                foreach (var child in g.Children) Walk(child, group);
            else if (model is GeometryModel3D geometry && geometry.Geometry is MeshGeometry3D mesh)
                result.Add((group.TransformBounds(mesh.Bounds), mesh.TriangleIndices.Count / 3));
        }
        Walk(scene.RootModel, Transform3D.Identity);
        return result;
    }
}
