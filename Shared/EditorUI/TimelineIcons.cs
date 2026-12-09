using System.Windows.Media;
using SkiaSharp;

namespace ServoAnimator;

public static class TimelineIcons
{
    public static Geometry Pencil { get; } = Shape("M1.5,10.5 L2.1,7.6 L8.5,1.2 L10.8,3.5 L4.4,9.9 Z M7.3,2.4 L9.6,4.7");
    private static readonly Geometry Keyboard = Shape("M1,3 H11 V9 H1 Z M3,5 H3.5 M5.8,5 H6.3 M8.5,5 H9 M3,7 H9");
    private static readonly SKPath Speaker = SKPath.ParseSvgPathData("M1,4 H3 L6,1.5 V10.5 L3,8 H1 Z M8,4 Q10,6 8,8 M9.5,2.5 Q13,6 9.5,9.5");
    private static readonly SKPath Film = SKPath.ParseSvgPathData("M1,1 H11 V11 H1 Z M3.5,1 V11 M8.5,1 V11 M1,4 H3.5 M1,8 H3.5 M8.5,4 H11 M8.5,8 H11");
    private static readonly SKPath Television = SKPath.ParseSvgPathData("M1,3 H11 V9 H1 Z M4,10.5 H8 M3.8,1 L6,3 L8.2,1");

    private static Geometry Shape(string path)
    {
        var geometry = Geometry.Parse(path);
        geometry.Freeze();
        return geometry;
    }

    internal static void DrawPencil(DrawingContext drawing, double x, double y, Brush color)
        => Draw(drawing, Pencil, x, y, color);

    internal static void DrawKeyboard(DrawingContext drawing, double x, double y, Brush color)
        => Draw(drawing, Keyboard, x, y, color);

    private static void Draw(DrawingContext drawing, Geometry geometry, double x, double y, Brush color)
    {
        var pen = new Pen(color, 1.15) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round };
        drawing.PushTransform(new TranslateTransform(x, y));
        drawing.DrawGeometry(null, pen, geometry);
        drawing.Pop();
    }

    internal static void DrawSpeaker(SKCanvas canvas, float x, float y, SKColor color)
        => Draw(canvas, Speaker, x, y, color);

    internal static void DrawFilm(SKCanvas canvas, float x, float y, SKColor color)
        => Draw(canvas, Film, x, y, color);

    internal static void DrawTv(SKCanvas canvas, float x, float y, SKColor color)
        => Draw(canvas, Television, x, y, color);

    private static void Draw(SKCanvas canvas, SKPath path, float x, float y, SKColor color)
    {
        using var pen = new SKPaint
        {
            Color = color, Style = SKPaintStyle.Stroke, StrokeWidth = 1.15f, IsAntialias = true,
            StrokeCap = SKStrokeCap.Round, StrokeJoin = SKStrokeJoin.Round,
        };
        canvas.Save();
        canvas.Translate(x, y);
        canvas.DrawPath(path, pen);
        canvas.Restore();
    }
}
