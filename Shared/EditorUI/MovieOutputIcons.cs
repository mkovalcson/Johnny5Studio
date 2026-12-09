using System.Windows;
using System.Windows.Media;

namespace ServoAnimator;

internal static class MovieOutputIcons
{
    private static readonly Geometry Tv = Make("M2,3 H10 A1,1 0 0 1 11,4 V8 A1,1 0 0 1 10,9 H2 A1,1 0 0 1 1,8 V4 A1,1 0 0 1 2,3 Z M4.2,10.6 H7.8 M4.3,1 L6,3 L7.7,1");
    private static readonly Geometry Head = Make("M1.1,4 L1.9,2.3 L4.7,3 M7.3,3 L10.1,2.3 L10.9,4 M1.3,7 A2,2 0 0 1 5.3,7 A2,2 0 0 1 1.3,7 Z M6.7,7 A2,2 0 0 1 10.7,7 A2,2 0 0 1 6.7,7 Z M5.3,6.6 H6.7 M4.3,10.6 H7.7");
    private static readonly Geometry Plus = Make("M14.5,6 H19.5 M17,3.5 V8.5");
    private static readonly Geometry Both = MakeBoth();

    private static Geometry Make(string data)
    {
        var geometry = Geometry.Parse(data);
        geometry.Freeze();
        return geometry;
    }

    private static Geometry MakeBoth()
    {
        var shiftedTv = Tv.Clone();
        shiftedTv.Transform = new TranslateTransform(23, 0);
        var combined = new GeometryGroup { Children = { Head, Plus, shiftedTv } };
        combined.Freeze();
        return combined;
    }

    internal static double Width(bool hardware) => hardware ? 40 : 17;

    internal static void Draw(DrawingContext drawing, double x, double y, bool hardware, Brush brush)
    {
        var pen = new Pen(brush, 1.15) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round };
        drawing.PushTransform(new TranslateTransform(x, y));
        drawing.DrawGeometry(null, pen, hardware ? Both : Tv);
        drawing.Pop();
    }
}
