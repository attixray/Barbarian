using Avalonia.Controls;
using Avalonia.Media;
using Shape = Avalonia.Controls.Shapes.Path;

namespace Barbarian.Desktop;

internal sealed partial class DesktopUi
{
    internal Control BuildIcon(double size = 19)
    {
        var drawing = new Canvas { Width = 20, Height = 20 };
        drawing.Children.Add(new Shape
        {
            Data = Geometry.Parse("M2.5 9.5 V17.5 H17.5 V9.5 M2.5 12 H17.5 M6 14.5 H7 M10 14.5 H11"),
            Stroke = Foreground, StrokeThickness = 1.4, StrokeJoin = PenLineJoin.Round
        });
        drawing.Children.Add(new Shape
        {
            Data = Geometry.Parse("M10 1.5 V9 M6.8 5.8 L10 9 L13.2 5.8"),
            Stroke = BuildArrow, StrokeThickness = 1.6, StrokeJoin = PenLineJoin.Round, StrokeLineCap = PenLineCap.Round
        });
        return new Viewbox { Width = size, Height = size, Child = drawing };
    }

    internal static Control Icon(string name, IBrush brush, double size = 19)
    {
        if (name == "Brand")
        {
            return new Viewbox
            {
                Width = size, Height = size,
                Child = new Shape
                {
                    Width = 16, Height = 16, Stretch = Stretch.Uniform, Fill = brush,
                    Data = Geometry.Parse("M 3,3 L 9,0 16,4 16,8 12,10 16,12 16,16 9,20 3,17 Z M 6,5 L 6,9 12,6 9,4 Z M 6,12 L 6,15 9,17 13,14 10,12 7,14 7,11 Z")
                }
            };
        }

        // Every drawing shares the same 20 × 20 viewport, including its optical margins.
        // Fitting each path to its own bounds would turn the minimize stroke into a tall block.
        var data = name switch
        {
            "Minimize" => "M4 10.5 H16",
            "Maximize" => "M4.5 4.5 H15.5 V15.5 H4.5 Z",
            "Restore" => "M7.5 4 H16 V12.5 M4 7.5 H12.5 V16 H4 Z",
            "Close" => "M5 5 L15 15 M15 5 L5 15",
            "Settings" => "M8.6 2 H11.4 L11.9 4.1 L12.9 4.5 L14.7 3.4 L16.6 5.3 L15.5 7.1 L15.9 8.1 L18 8.6 V11.4 L15.9 11.9 L15.5 12.9 L16.6 14.7 L14.7 16.6 L12.9 15.5 L11.9 15.9 L11.4 18 H8.6 L8.1 15.9 L7.1 15.5 L5.3 16.6 L3.4 14.7 L4.5 12.9 L4.1 11.9 L2 11.4 V8.6 L4.1 8.1 L4.5 7.1 L3.4 5.3 L5.3 3.4 L7.1 4.5 L8.1 4.1 Z M13 10 A3 3 0 1 1 7 10 A3 3 0 1 1 13 10 Z",
            "More" => "M5 10 A1.3 1.3 0 1 1 2.4 10 A1.3 1.3 0 1 1 5 10 Z M11.3 10 A1.3 1.3 0 1 1 8.7 10 A1.3 1.3 0 1 1 11.3 10 Z M17.6 10 A1.3 1.3 0 1 1 15 10 A1.3 1.3 0 1 1 17.6 10 Z",
            "Delete" => "M3 5.5 H17 M7 5.3 V3.4 H13 V5.3 M5 7.7 L5.7 16.3 Q5.8 17.3 6.9 17.3 H13.1 Q14.2 17.3 14.3 16.3 L15 7.7 M8.1 8.7 L8.3 14.4 M11.9 8.7 L11.7 14.4",
            "Play" => "M4 3.8 Q4 2.4 5.3 3.1 L16.8 9.1 Q18.2 9.9 16.8 10.8 L5.3 16.9 Q4 17.6 4 16.2 Z",
            "VS" => "M2 6 L4.6 4.8 L8.3 7.6 L14.4 2.5 L18 4 V16 L14.4 17.5 L8.3 12.4 L4.6 15.2 L2 14 Z M4.3 7.6 V12.4 L6.8 10 Z M10.4 10 L14.2 13.1 V6.9 Z",
            "Copy" => "M7.5 5 V3.8 Q7.5 2.5 8.8 2.5 H15.8 Q17.1 2.5 17.1 3.8 V12 Q17.1 13.3 15.8 13.3 H15 M4.4 6.7 H11.6 Q13 6.7 13 8.1 V16 Q13 17.4 11.6 17.4 H4.4 Q3 17.4 3 16 V8.1 Q3 6.7 4.4 6.7 Z",
            "Edit" => "M3 16.9 L4 12.7 L13.2 3.5 Q14.4 2.3 15.5 3.4 L16.6 4.5 Q17.7 5.6 16.5 6.8 L7.3 16 Z M11.4 5.3 L14.7 8.6",
            "Check" => "M3.3 10.1 L7.8 14.5 L16.9 5.3",
            "Expand" => "M8.4 3.5 H4.6 Q3.3 3.5 3.3 4.8 V15.4 Q3.3 16.7 4.6 16.7 H15.2 Q16.5 16.7 16.5 15.4 V11.6 M11.1 3.3 H16.7 V8.9 M16.4 3.6 L9.3 10.7",
            "Collapse" => "M4.5 7.5 L10 13 L15.5 7.5",
            "Right" => "M7.5 4.5 L13 10 L7.5 15.5",
            "Git" => "M5.5 6 V13.5 M5.7 12.3 C6.4 9.3 14.3 11 14.3 6.8 M7.5 4 A2 2 0 1 1 3.5 4 A2 2 0 1 1 7.5 4 Z M7.5 15.7 A2 2 0 1 1 3.5 15.7 A2 2 0 1 1 7.5 15.7 Z M16.3 4.6 A2 2 0 1 1 12.3 4.6 A2 2 0 1 1 16.3 4.6 Z",
            "Folder" => "M2.3 14.3 V5.1 Q2.3 3.8 3.6 3.8 H7.3 L9.3 6 H15 Q16.4 6 16.4 7.3 V8.4 M3.1 16.2 L5.2 9.4 Q5.5 8.5 6.6 8.5 H17.7 L15.7 15.3 Q15.4 16.2 14.4 16.2 Z",
            "Broom" => "M10.8 9.2 L16.7 3.3 M7.9 8 L12.4 12.5 L10 15.8 Q8.7 17.4 6.6 17 L2.4 15.7 Q4.5 14.7 5.2 12.4 Z M6.8 10 L10.8 14 M5.9 16.4 L7.4 14.5",
            "Stop" => "M5.4 4.2 H14.6 Q15.8 4.2 15.8 5.4 V14.6 Q15.8 15.8 14.6 15.8 H5.4 Q4.2 15.8 4.2 14.6 V5.4 Q4.2 4.2 5.4 4.2 Z",
            "Plus" => "M10 4 V16 M4 10 H16",
            "Error" => "M17.5 10 A7.5 7.5 0 1 1 2.5 10 A7.5 7.5 0 1 1 17.5 10 Z M10 5.8 V10.4 M10 13.5 V13.6",
            "About" => "M17.5 10 A7.5 7.5 0 1 1 2.5 10 A7.5 7.5 0 1 1 17.5 10 Z M10 9.4 V14 M10 6 V6.1",
            "Running" => "M16.4 7.2 A7 7 0 1 0 16.8 12 M16.7 3.5 V7.5 H12.7",
            _ => throw new ArgumentOutOfRangeException(nameof(name), name, "Unknown icon")
        };
        var filled = name is "Play" or "Stop" or "VS" or "More";
        return new Viewbox
        {
            Width = size,
            Height = size,
            Child = new Shape
            {
                Data = Geometry.Parse(data),
                Width = 20, Height = 20, Stretch = Stretch.None,
                Fill = filled ? brush : null,
                Stroke = filled ? null : brush,
                StrokeThickness = name is "Minimize" or "Maximize" or "Restore" or "Close" ? 1.4 : 1.65,
                StrokeLineCap = PenLineCap.Round,
                StrokeJoin = PenLineJoin.Round
            }
        };
    }
}
