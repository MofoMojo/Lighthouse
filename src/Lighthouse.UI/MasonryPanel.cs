using System.Windows;
using System.Windows.Controls;

namespace Lighthouse.UI;

/// <summary>
/// Rowless responsive Masonry panel supporting per-child multi-column spans.
/// Always places each child into the shortest available column slot with zero hard rows.
/// </summary>
public sealed class MasonryPanel : Panel
{
    public static readonly DependencyProperty ColumnsProperty = DependencyProperty.Register(
        nameof(Columns), typeof(int), typeof(MasonryPanel),
        new FrameworkPropertyMetadata(3, FrameworkPropertyMetadataOptions.AffectsMeasure | FrameworkPropertyMetadataOptions.AffectsArrange));

    public static readonly DependencyProperty GapProperty = DependencyProperty.Register(
        nameof(Gap), typeof(double), typeof(MasonryPanel),
        new FrameworkPropertyMetadata(12.0, FrameworkPropertyMetadataOptions.AffectsMeasure | FrameworkPropertyMetadataOptions.AffectsArrange));

    public static readonly DependencyProperty ColumnSpanProperty = DependencyProperty.RegisterAttached(
        "ColumnSpan", typeof(int), typeof(MasonryPanel),
        new FrameworkPropertyMetadata(1, FrameworkPropertyMetadataOptions.AffectsParentMeasure | FrameworkPropertyMetadataOptions.AffectsParentArrange));

    public int Columns
    {
        get => (int)GetValue(ColumnsProperty);
        set => SetValue(ColumnsProperty, Math.Max(1, value));
    }

    public double Gap
    {
        get => (double)GetValue(GapProperty);
        set => SetValue(GapProperty, Math.Max(0, value));
    }

    public static int GetColumnSpan(UIElement element) => (int)element.GetValue(ColumnSpanProperty);
    public static void SetColumnSpan(UIElement element, int value) => element.SetValue(ColumnSpanProperty, Math.Max(1, value));

    protected override Size MeasureOverride(Size availableSize)
    {
        var cols = Math.Max(1, Columns);
        var gap = Math.Max(0, Gap);
        var totalWidth = double.IsInfinity(availableSize.Width) ? 980.0 : Math.Max(100.0, availableSize.Width);
        var colWidth = Math.Max(60.0, (totalWidth - gap * (cols - 1)) / cols);

        var colHeights = new double[cols];

        foreach (UIElement child in InternalChildren)
        {
            if (child.Visibility == Visibility.Collapsed) continue;
            var span = Math.Clamp(GetColumnSpan(child), 1, cols);
            var childWidth = span * colWidth + (span - 1) * gap;

            child.Measure(new Size(childWidth, double.PositiveInfinity));
            var childHeight = child.DesiredSize.Height;

            var (bestCol, startY) = FindBestSlot(colHeights, span);
            var nextY = startY + childHeight + gap;
            for (var c = bestCol; c < bestCol + span; c++)
                colHeights[c] = nextY;
        }

        var maxH = colHeights.Length > 0 ? colHeights.Max() : 0;
        if (maxH > gap) maxH -= gap;
        return new Size(totalWidth, Math.Max(0, maxH));
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        var cols = Math.Max(1, Columns);
        var gap = Math.Max(0, Gap);
        var totalWidth = Math.Max(100.0, finalSize.Width);
        var colWidth = Math.Max(60.0, (totalWidth - gap * (cols - 1)) / cols);

        var colHeights = new double[cols];

        foreach (UIElement child in InternalChildren)
        {
            if (child.Visibility == Visibility.Collapsed) continue;
            var span = Math.Clamp(GetColumnSpan(child), 1, cols);
            var childWidth = span * colWidth + (span - 1) * gap;
            var childHeight = child.DesiredSize.Height;

            var (bestCol, startY) = FindBestSlot(colHeights, span);
            var x = bestCol * (colWidth + gap);
            child.Arrange(new Rect(x, startY, childWidth, childHeight));

            var nextY = startY + childHeight + gap;
            for (var c = bestCol; c < bestCol + span; c++)
                colHeights[c] = nextY;
        }

        var maxH = colHeights.Length > 0 ? colHeights.Max() : 0;
        if (maxH > gap) maxH -= gap;
        return new Size(totalWidth, Math.Max(finalSize.Height, maxH));
    }

    private static (int BestCol, double StartY) FindBestSlot(double[] colHeights, int span)
    {
        var bestCol = 0;
        var bestY = double.PositiveInfinity;

        for (var start = 0; start <= colHeights.Length - span; start++)
        {
            var slotY = 0.0;
            for (var c = start; c < start + span; c++)
                if (colHeights[c] > slotY) slotY = colHeights[c];

            if (slotY < bestY - 0.5)
            {
                bestY = slotY;
                bestCol = start;
            }
        }

        return (bestCol, bestY);
    }
}
