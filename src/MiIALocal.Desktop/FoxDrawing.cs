using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using static System.Math;

namespace MiIALocal.Desktop;

// Articulaciones en coordenadas de la ilustración original (1254 × 1254).
internal sealed class FoxDrawing : CompanionDrawing
{
    private readonly DrawingGroup scene = new();
    internal override DrawingImage Image { get; }
    private readonly Drawing trunk, tail, face, leftEar, rightEar;
    private static readonly Brush Copper = new LinearGradientBrush(Color.FromRgb(168, 77, 40), Color.FromRgb(63, 31, 23), 90);
    private static readonly Brush Light = new SolidColorBrush(Color.FromRgb(139, 255, 223));
    private static readonly Brush Shade = new RadialGradientBrush(Color.FromRgb(23, 25, 26), Colors.Transparent)
    {
        GradientStops = new() { new(Color.FromRgb(23, 25, 26), .72), new(Color.FromArgb(0,23,25,26), 1) }
    };

    internal FoxDrawing()
    {
        Image = new(scene);
        var bitmap = new BitmapImage(new Uri("pack://application:,,,/Assets/forjita.png"));
        var bounds = new Rect(0, 0, 1254, 1254);
        var art = new ImageDrawing(bitmap, bounds);
        Drawing Part(Geometry mask)
        {
            var layer = new DrawingGroup { ClipGeometry = mask };
            layer.Children.Add(art);
            layer.Freeze();
            return layer;
        }
        var ears = Geometry.Parse("M365,313 Q450,184 623,180 L711,194 Q850,240 916,397 L1020,0 282,0 Z");
        var head = Geometry.Parse("M282,325 L360,308 351,0 987,0 982,554 757,620 714,603 Q548,611 454,565 L363,499 344,450 290,409 Z");
        var plume = Geometry.Parse("M731,906 Q795,974 857,916 Q860,859 838,812 L842,771 921,651 1120,642 1120,1111 762,1053 Z");
        tail = Part(plume);
        trunk = Part(new CombinedGeometry(GeometryCombineMode.Exclude, new RectangleGeometry(bounds),
            new CombinedGeometry(GeometryCombineMode.Union, head, plume)));
        face = Part(new CombinedGeometry(GeometryCombineMode.Exclude, head, ears));
        leftEar = Part(new CombinedGeometry(GeometryCombineMode.Intersect, ears, new RectangleGeometry(new Rect(0,0,655,400))));
        rightEar = Part(new CombinedGeometry(GeometryCombineMode.Intersect, ears, new RectangleGeometry(new Rect(655,0,500,400))));
    }

    internal override void Pose(double t, double sleep, double alert, double jump, double thought, double speech, double blink)
    {
        using var dc = scene.Open();
        var breath = Sin(t * 2.45);
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(-45,-145,1344,1410));
        dc.PushTransform(new TranslateTransform(0, -132 * jump));
        dc.PushTransform(new ScaleTransform(1, 1 + .011 * breath - .062 * sleep, 595, 1196));
        dc.PushTransform(new RotateTransform(9 * Sin(3 * t) * (1 - sleep) + 10 * sleep, 751, 977));
        dc.DrawDrawing(tail);
        dc.Pop();
        dc.DrawDrawing(trunk);
        dc.PushTransform(new TranslateTransform(0, -10 * breath + 50 * sleep));
        dc.PushTransform(new RotateTransform(thought * (-11 + 2 * Sin(4 * t)) + 7 * sleep + 2 * jump, 601, 570));
        dc.DrawEllipse(Copper, null, new Point(490,249), 105, 43);
        dc.DrawEllipse(Copper, null, new Point(811,277), 85, 51);
        void Ear(Drawing part, double x, double y, double sign)
        {
            dc.PushTransform(new RotateTransform(sign * (10 * alert - 11 * sleep), x, y));
            dc.PushTransform(new ScaleTransform(1, 1 + .13 * alert - .19 * sleep, x, y));
            dc.DrawDrawing(part);
            dc.Pop(); dc.Pop();
        }
        Ear(leftEar, 378, 300, 1);
        Ear(rightEar, 896, 356, -1);
        dc.DrawDrawing(face);
        dc.PushTransform(new RotateTransform(7.4, 611, 407));
        var closed = Max(sleep, blink);
        if (closed > 0)
        {
            foreach (double x in new[] { 505d, 720d })
            {
                dc.DrawEllipse(Shade, null, new Point(x,408), 63, 80);
                dc.DrawEllipse(Light, null, new Point(x,408), 26 + 6 * closed, 45 - 38 * closed);
            }
        }
        var quiet = Max(sleep, thought);
        if (speech > 0 || quiet > 0)
        {
            dc.DrawEllipse(Shade, null, new Point(616,478), 76, 67);
            double opening = speech * (.52 + .48 * Sin(t * 25)) * (1 - quiet);
            dc.DrawEllipse(Brushes.Black, null, new Point(616,473), 38 - 9 * quiet, 8 + opening * 32);
            dc.DrawEllipse(Light, null, new Point(616,471), 33 - 12 * quiet, 5 + opening * 23);
        }
        dc.Pop(); dc.Pop(); dc.Pop(); dc.Pop(); dc.Pop();
        if (sleep > .4)
        {
            dc.PushOpacity(sleep);
            for (int i = 0; i < 3; i++)
            {
                var y = 300 - i * 92 + Sin(t * 2 + i) * 14;
                var x = 997 + i * 48;
                var pen = new Pen(Light, 12);
                dc.DrawLine(pen, new(x,y), new(x+53,y));
                dc.DrawLine(pen, new(x+53,y), new(x,y+56));
                dc.DrawLine(pen, new(x,y+56), new(x+53,y+56));
            }
            dc.Pop();
        }
    }
}
