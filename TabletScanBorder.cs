using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Color = System.Windows.Media.Color;
using Pen = System.Windows.Media.Pen;
using Point = System.Windows.Point;

namespace Poe2BuildSync;

internal sealed class TabletScanBorder : FrameworkElement
{
    private static readonly DependencyProperty PositionProperty = DependencyProperty.Register(
        "Position", typeof(double), typeof(TabletScanBorder),
        new FrameworkPropertyMetadata(0d, FrameworkPropertyMetadataOptions.AffectsRender));

    internal static readonly SolidColorBrush TrackBrush = Brush(49, 89, 69);
    private static readonly Pen[] Trail = [.. new byte[] { 20, 31, 43, 59, 79, 105, 135, 171, 209, 255 }
        .Select(alpha =>
        {
            var brush = new SolidColorBrush(Color.FromArgb(alpha, 119, 240, 168));
            var pen = new Pen(brush, 2);
            pen.Freeze();
            return pen;
        })];

    internal TabletScanBorder()
    {
        IsHitTestVisible = false;
        Visibility = Visibility.Collapsed;
        SetResourceReference(ReduceMotionProperty,"ReduceMotion");
        IsVisibleChanged += (_, _) => UpdateMotion();
    }

    private static readonly DependencyProperty ReduceMotionProperty = DependencyProperty.Register(
        "ReduceMotion",typeof(bool),typeof(TabletScanBorder),new PropertyMetadata(false,
            (sender,_)=>((TabletScanBorder)sender).UpdateMotion()));

    private void UpdateMotion()
    {
        if (!IsVisible || !SystemParameters.ClientAreaAnimation || (bool)GetValue(ReduceMotionProperty))
        {
            BeginAnimation(PositionProperty, null);
            return;
        }

        var sweep = new DoubleAnimation(0, 1, TimeSpan.FromSeconds(2.8))
        {
            RepeatBehavior = RepeatBehavior.Forever
        };
        Timeline.SetDesiredFrameRate(sweep, 30);
        BeginAnimation(PositionProperty, sweep);
    }

    private static SolidColorBrush Brush(byte red, byte green, byte blue)
    {
        var brush = new SolidColorBrush(Color.FromRgb(red, green, blue));
        brush.Freeze();
        return brush;
    }

    protected override void OnRender(DrawingContext drawing)
    {
        double width = RenderSize.Width - 1;
        double height = RenderSize.Height - 1;
        if (width <= 0 || height <= 0)
            return;

        drawing.PushTransform(new TranslateTransform(0.5, 0.5));
        double perimeter = 2 * (width + height);
        double position = (double)GetValue(PositionProperty);
        double length = perimeter * 0.02;
        for (int i = 0; i < Trail.Length; i++)
            DrawSegment(drawing, Trail[i], (position * perimeter + i * length) % perimeter, length, width, height);
        drawing.Pop();
    }

    private static void DrawSegment(DrawingContext drawing, Pen pen, double start, double length,
        double width, double height)
    {
        // Continue along the next edge when a segment straddles a corner.
        ReadOnlySpan<double> edges = [width, height, width, height];
        int edge = 0;
        while (edge < edges.Length - 1 && start >= edges[edge])
        {
            start -= edges[edge];
            edge++;
        }
        start = Math.Min(start, edges[edge]);

        while (length > 0)
        {
            double step = Math.Min(length, edges[edge] - start);
            drawing.DrawLine(pen, Along(edge, start), Along(edge, start + step));
            length -= step;
            start = 0;
            edge = (edge + 1) % edges.Length;
        }

        Point Along(int side, double offset) => side switch
        {
            0 => new(offset, 0),
            1 => new(width, offset),
            2 => new(width - offset, height),
            _ => new(0, height - offset)
        };
    }
}
