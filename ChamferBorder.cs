using Brush = System.Windows.Media.Brush;
using Size = System.Windows.Size;
using Point = System.Windows.Point;
using Pen = System.Windows.Media.Pen;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Poe2BuildSync;

/// <summary>
/// A border with cut (chamfered) corners and optional gold corner brackets, in the style of Path of Exile 2 panels.
/// </summary>
public class ChamferBorder : Decorator
{
    private static FrameworkPropertyMetadata Render(object? def) =>
        new(def, FrameworkPropertyMetadataOptions.AffectsRender);

    public static readonly DependencyProperty FillProperty =
        DependencyProperty.Register(nameof(Fill), typeof(Brush), typeof(ChamferBorder), Render(null));
    public static readonly DependencyProperty StrokeProperty =
        DependencyProperty.Register(nameof(Stroke), typeof(Brush), typeof(ChamferBorder), Render(null));
    public static readonly DependencyProperty StrokeThicknessProperty =
        DependencyProperty.Register(nameof(StrokeThickness), typeof(double), typeof(ChamferBorder), Render(1.0));
    public static readonly DependencyProperty ChamferProperty =
        DependencyProperty.Register(nameof(Chamfer), typeof(double), typeof(ChamferBorder), Render(8.0));
    public static readonly DependencyProperty BracketBrushProperty =
        DependencyProperty.Register(nameof(BracketBrush), typeof(Brush), typeof(ChamferBorder), Render(null));
    public static readonly DependencyProperty BracketLengthProperty =
        DependencyProperty.Register(nameof(BracketLength), typeof(double), typeof(ChamferBorder), Render(0.0));
    public static readonly DependencyProperty PaddingProperty =
        DependencyProperty.Register(nameof(Padding), typeof(Thickness), typeof(ChamferBorder),
            new FrameworkPropertyMetadata(new Thickness(0), FrameworkPropertyMetadataOptions.AffectsMeasure));

    public Brush? Fill { get => (Brush?)GetValue(FillProperty); set => SetValue(FillProperty, value); }
    public Brush? Stroke { get => (Brush?)GetValue(StrokeProperty); set => SetValue(StrokeProperty, value); }
    public double StrokeThickness { get => (double)GetValue(StrokeThicknessProperty); set => SetValue(StrokeThicknessProperty, value); }
    public double Chamfer { get => (double)GetValue(ChamferProperty); set => SetValue(ChamferProperty, value); }
    public Brush? BracketBrush { get => (Brush?)GetValue(BracketBrushProperty); set => SetValue(BracketBrushProperty, value); }
    public double BracketLength { get => (double)GetValue(BracketLengthProperty); set => SetValue(BracketLengthProperty, value); }
    public Thickness Padding { get => (Thickness)GetValue(PaddingProperty); set => SetValue(PaddingProperty, value); }

    protected override Size MeasureOverride(Size constraint)
    {
        var pad = Padding;
        var extra = new Size(pad.Left + pad.Right, pad.Top + pad.Bottom);
        if (Child is null) return extra;
        Child.Measure(new Size(Math.Max(0, constraint.Width - extra.Width), Math.Max(0, constraint.Height - extra.Height)));
        return new Size(Child.DesiredSize.Width + extra.Width, Child.DesiredSize.Height + extra.Height);
    }

    protected override Size ArrangeOverride(Size arrangeSize)
    {
        var pad = Padding;
        Child?.Arrange(new Rect(pad.Left, pad.Top,
            Math.Max(0, arrangeSize.Width - pad.Left - pad.Right),
            Math.Max(0, arrangeSize.Height - pad.Top - pad.Bottom)));
        return arrangeSize;
    }

    protected override void OnRender(DrawingContext dc)
    {
        var w = ActualWidth;
        var h = ActualHeight;
        if (w <= 0 || h <= 0) return;

        var t = StrokeThickness;
        var half = t / 2;
        var c = Math.Min(Chamfer, Math.Min(w, h) / 2);
        var (x0, y0, x1, y1) = (half, half, w - half, h - half);

        var geometry = new StreamGeometry();
        using (var ctx = geometry.Open())
        {
            ctx.BeginFigure(new Point(x0 + c, y0), isFilled: Fill is not null, isClosed: true);
            ctx.PolyLineTo([
                new Point(x1 - c, y0), new Point(x1, y0 + c), new Point(x1, y1 - c),
                new Point(x1 - c, y1), new Point(x0 + c, y1), new Point(x0, y1 - c), new Point(x0, y0 + c)
            ], isStroked: true, isSmoothJoin: false);
        }
        geometry.Freeze();

        var pen = Stroke is null || t <= 0 ? null : new Pen(Stroke, t) { LineJoin = PenLineJoin.Miter };
        dc.DrawGeometry(Fill, pen, geometry);

        if (BracketBrush is null || BracketLength <= 0) return;
        var l = BracketLength;
        var bp = new Pen(BracketBrush, 2) { StartLineCap = PenLineCap.Flat, EndLineCap = PenLineCap.Flat };
        void Bracket(double x, double y, int sx, int sy)
        {
            dc.DrawLine(bp, new Point(x, y), new Point(x + sx * l, y));
            dc.DrawLine(bp, new Point(x, y), new Point(x, y + sy * l));
        }
        Bracket(1, 1, 1, 1);
        Bracket(w - 1, 1, -1, 1);
        Bracket(1, h - 1, 1, -1);
        Bracket(w - 1, h - 1, -1, -1);
    }
}
