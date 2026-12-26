using System.Windows;
using System.Windows.Controls;

namespace TarkovHelper.Pages.Components;

/// <summary>
/// Lays its children out left to right and wraps them like a WrapPanel, and gives the first child
/// the width that is left on its line. The quest page's filter bar uses it for a search box that
/// fills a wide window, while a narrow window keeps every other control reachable on a second or
/// third line.
/// <para>
/// The first child counts with its MinWidth when the lines are broken, not with the width it asks
/// for: a text box asks for the width of its text, and the bar would rearrange while the user
/// types.
/// </para>
/// </summary>
public sealed class FillFirstWrapPanel : Panel
{
    protected override Size MeasureOverride(Size availableSize)
    {
        foreach (UIElement child in InternalChildren)
        {
            child.Measure(new Size(availableSize.Width, double.PositiveInfinity));
        }

        // Measured again with the width it will get. A child that is arranged narrower than it
        // measured is clipped, and a text box would then hide the end of a long text and the caret.
        if (InternalChildren.Count > 0 && !double.IsInfinity(availableSize.Width))
        {
            var firstLine = Lines(availableSize.Width).First();
            InternalChildren[0].Measure(
                new Size(FirstChildWidth(firstLine, availableSize.Width), double.PositiveInfinity));
        }

        double width = 0, height = 0;
        foreach (var line in Lines(availableSize.Width))
        {
            width = Math.Max(width, line.Width);
            height += line.Height;
        }
        return new Size(width, height);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        var y = 0.0;
        foreach (var line in Lines(finalSize.Width))
        {
            var x = 0.0;
            for (var i = line.Start; i < line.End; i++)
            {
                var child = InternalChildren[i];
                var width = i == 0 ? FirstChildWidth(line, finalSize.Width) : WidthOf(i);
                child.Arrange(new Rect(x, y, width, line.Height));
                x += width;
            }
            y += line.Height;
        }
        return finalSize;
    }

    private readonly record struct Line(int Start, int End, double Width, double Height);

    private IEnumerable<Line> Lines(double available)
    {
        var start = 0;
        double width = 0, height = 0;
        for (var i = 0; i < InternalChildren.Count; i++)
        {
            var childWidth = WidthOf(i);
            if (i > start && width + childWidth > available)
            {
                yield return new Line(start, i, width, height);
                (start, width, height) = (i, 0, 0);
            }
            width += childWidth;
            height = Math.Max(height, InternalChildren[i].DesiredSize.Height);
        }
        if (start < InternalChildren.Count)
            yield return new Line(start, InternalChildren.Count, width, height);
    }

    /// <summary>The width of the first child, its margin included: its own and what its line has left.</summary>
    private double FirstChildWidth(Line line, double available)
        => WidthOf(0) + Math.Max(0, available - line.Width);

    /// <summary>The width a child counts with, its margin included.</summary>
    private double WidthOf(int index)
    {
        var child = InternalChildren[index];
        return index == 0 && child is FrameworkElement first
            ? first.MinWidth + first.Margin.Left + first.Margin.Right
            : child.DesiredSize.Width;
    }
}
