using Avalonia;
using Avalonia.Controls;

namespace Barbarian.Desktop;

internal sealed class ProfileRowLabel : Panel
{
    private const double HorizontalGap = 9;
    private const double LineGap = 1;

    private readonly TextBlock name;
    private readonly TextBlock details;
    private bool useSecondLine;

    internal ProfileRowLabel(TextBlock name, TextBlock details)
    {
        this.name = name;
        this.details = details;
        Children.Add(name);
        Children.Add(details);
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        name.Measure(availableSize);
        details.Measure(availableSize);
        var nameSize = name.DesiredSize;
        var detailSize = details.DesiredSize;
        if (detailSize.Width == 0)
        {
            useSecondLine = false;
            return nameSize;
        }

        var inlineWidth = nameSize.Width + HorizontalGap + detailSize.Width;
        useSecondLine = inlineWidth > availableSize.Width;
        return useSecondLine
            ? new Size(Math.Max(nameSize.Width, detailSize.Width), nameSize.Height + LineGap + detailSize.Height)
            : new Size(inlineWidth, Math.Max(nameSize.Height, detailSize.Height));
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        var detailWidth = Math.Min(details.DesiredSize.Width, finalSize.Width);
        var detailLeft = finalSize.Width - detailWidth;
        if (useSecondLine)
        {
            var nameHeight = name.DesiredSize.Height;
            var detailHeight = details.DesiredSize.Height;
            var top = Math.Max(0, (finalSize.Height - nameHeight - LineGap - detailHeight) / 2);
            name.Arrange(new Rect(0, top, finalSize.Width, nameHeight));
            details.Arrange(new Rect(detailLeft, top + nameHeight + LineGap, detailWidth, detailHeight));
        }
        else
        {
            var nameWidth = detailWidth == 0 ? finalSize.Width : Math.Max(0, detailLeft - HorizontalGap);
            name.Arrange(new Rect(0, 0, nameWidth, finalSize.Height));
            details.Arrange(new Rect(detailLeft, 0, detailWidth, finalSize.Height));
        }

        return finalSize;
    }
}
