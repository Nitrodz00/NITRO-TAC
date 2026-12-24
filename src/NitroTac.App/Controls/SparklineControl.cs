using System.Windows;
using System.Windows.Media;

namespace NitroTac.App.Controls;

public sealed class SparklineControl : FrameworkElement
{
    public static readonly DependencyProperty ValuesProperty = DependencyProperty.Register(
        nameof(Values), typeof(IReadOnlyList<double>), typeof(SparklineControl),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty StrokeBrushProperty = DependencyProperty.Register(
        nameof(StrokeBrush), typeof(Brush), typeof(SparklineControl),
        new FrameworkPropertyMetadata(Brushes.Orange, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty SecondaryValuesProperty = DependencyProperty.Register(
        nameof(SecondaryValues), typeof(IReadOnlyList<double>), typeof(SparklineControl),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty SecondaryStrokeBrushProperty = DependencyProperty.Register(
        nameof(SecondaryStrokeBrush), typeof(Brush), typeof(SparklineControl),
        new FrameworkPropertyMetadata(Brushes.Teal, FrameworkPropertyMetadataOptions.AffectsRender));

    public IReadOnlyList<double>? Values
    {
        get => (IReadOnlyList<double>?)GetValue(ValuesProperty);
        set => SetValue(ValuesProperty, value);
    }

    public Brush StrokeBrush
    {
        get => (Brush)GetValue(StrokeBrushProperty);
        set => SetValue(StrokeBrushProperty, value);
    }

    public IReadOnlyList<double>? SecondaryValues
    {
        get => (IReadOnlyList<double>?)GetValue(SecondaryValuesProperty);
        set => SetValue(SecondaryValuesProperty, value);
    }

    public Brush SecondaryStrokeBrush
    {
        get => (Brush)GetValue(SecondaryStrokeBrushProperty);
        set => SetValue(SecondaryStrokeBrushProperty, value);
    }

    protected override void OnRender(DrawingContext dc)
    {
        var w = ActualWidth;
        var h = ActualHeight;
        if (w <= 4 || h <= 4) return;

        // Grid lines (25%, 50%, 75%)
        var gridPen = new Pen(new SolidColorBrush(Color.FromArgb(45, 159, 176, 196)), 1);
        gridPen.Freeze();
        foreach (var frac in new[] { 0.25, 0.5, 0.75 })
        {
            var y = h * frac;
            dc.DrawLine(gridPen, new Point(0, y), new Point(w, y));
        }

        DrawSeries(dc, SecondaryValues, SecondaryStrokeBrush, w, h, fill: false);
        DrawSeries(dc, Values, StrokeBrush, w, h, fill: true);
    }

    private static Point PointAt(IReadOnlyList<double> data, int i, double w, double h)
    {
        var stepX = w / Math.Max(1, data.Count - 1);
        var x = i * stepX;
        var y = h - (Math.Clamp(data[i], 0, 100) / 100.0) * (h - 8) - 4;
        return new Point(x, y);
    }

    private static void DrawSeries(DrawingContext dc, IReadOnlyList<double>? data, Brush brush, double w, double h, bool fill)
    {
        if (data == null || data.Count < 2) return;

        var pts = new Point[data.Count];
        for (int i = 0; i < data.Count; i++) pts[i] = PointAt(data, i, w, h);

        // Smooth curve using midpoint quadratic Beziers
        var geom = new StreamGeometry();
        using (var ctx = geom.Open())
        {
            ctx.BeginFigure(pts[0], isFilled: false, isClosed: false);
            for (int i = 1; i < pts.Length - 1; i++)
            {
                var mid = new Point((pts[i].X + pts[i + 1].X) / 2, (pts[i].Y + pts[i + 1].Y) / 2);
                ctx.QuadraticBezierTo(pts[i], mid, isStroked: true, isSmoothJoin: true);
            }
            ctx.LineTo(pts[^1], isStroked: true, isSmoothJoin: true);
        }
        geom.Freeze();

        if (fill)
        {
            var area = new StreamGeometry();
            using (var ctx = area.Open())
            {
                ctx.BeginFigure(new Point(pts[0].X, h), isFilled: true, isClosed: true);
                ctx.LineTo(pts[0], isStroked: false, isSmoothJoin: false);
                for (int i = 1; i < pts.Length - 1; i++)
                {
                    var mid = new Point((pts[i].X + pts[i + 1].X) / 2, (pts[i].Y + pts[i + 1].Y) / 2);
                    ctx.QuadraticBezierTo(pts[i], mid, isStroked: false, isSmoothJoin: true);
                }
                ctx.LineTo(pts[^1], isStroked: false, isSmoothJoin: false);
                ctx.LineTo(new Point(pts[^1].X, h), isStroked: false, isSmoothJoin: false);
            }
            area.Freeze();

            var color = (brush as SolidColorBrush)?.Color ?? Color.FromRgb(0, 255, 56);
            var fillBrush = new LinearGradientBrush(
                Color.FromArgb(fill ? (byte)74 : (byte)0, color.R, color.G, color.B),
                Color.FromArgb(0, color.R, color.G, color.B), 90);
            fillBrush.Freeze();
            dc.DrawGeometry(fillBrush, null, area);
        }

        var pen = new Pen(brush, fill ? 2.2 : 1.6) { LineJoin = PenLineJoin.Round, StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
        pen.Freeze();
        dc.DrawGeometry(null, pen, geom);

        // Live endpoint: soft halo + bright core dot
        var last = pts[^1];
        var c = (brush as SolidColorBrush)?.Color ?? Color.FromRgb(0, 255, 56);
        var halo = new SolidColorBrush(Color.FromArgb(70, c.R, c.G, c.B));
        halo.Freeze();
        dc.DrawEllipse(halo, null, last, 7, 7);
        var core = new SolidColorBrush(Color.FromArgb(255, c.R, c.G, c.B));
        core.Freeze();
        dc.DrawEllipse(core, null, last, 2.8, 2.8);
    }
}
