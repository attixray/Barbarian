using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Barbarian.Core;

namespace Barbarian.Desktop;

/// <summary>Background pictures shipped with the app and the veil that keeps text readable over them.</summary>
internal static class Backdrop
{
    private const string AboutResource = "Barbarian.Background.About";
    private static readonly Dictionary<string, Bitmap> cache = [];

    internal static BackgroundImage[] Choices { get; } = Enum.GetValues<BackgroundImage>();

    internal static Bitmap? Picture(BackgroundImage image) => image switch
    {
        BackgroundImage.Highlands => Load("Barbarian.Background.Main1"),
        BackgroundImage.Sunset => Load("Barbarian.Background.Main2"),
        BackgroundImage.Shepherd => Load("Barbarian.Background.Main3"),
        _ => null
    };

    internal static string Name(DesktopUi ui, BackgroundImage image) => image switch
    {
        BackgroundImage.Highlands => ui.T("Highlands", "Hegyvidék"),
        BackgroundImage.Sunset => ui.T("Sunset", "Naplemente"),
        BackgroundImage.Shepherd => ui.T("Shepherd", "Pásztor"),
        _ => ui.T("None", "Nincs")
    };

    /// <summary>Places <paramref name="content"/> over the chosen picture, or returns it unchanged without one.</summary>
    internal static Control Wrap(DesktopUi ui, Control content, BackgroundImage image)
    {
        if (Picture(image) is not { } bitmap)
            return content;
        var veil = new Border { Background = ui.Background, Opacity = .72, IsHitTestVisible = false };
        return Layer(bitmap, veil, content, HorizontalAlignment.Center);
    }

    /// <summary>The About page picture, faded strongly behind the heading at the top and the licenses and Close button at the bottom, and lightly over the face in between.</summary>
    internal static Control WrapAbout(DesktopUi ui, Control content)
    {
        if (Load(AboutResource) is not { } bitmap)
            return content;
        var veil = new Border { IsHitTestVisible = false };
        void Paint() => veil.Background = new LinearGradientBrush
        {
            StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
            EndPoint = new RelativePoint(0, 1, RelativeUnit.Relative),
            GradientStops =
            {
                new GradientStop(WithAlpha(ui.Background.Color, .92), 0),
                new GradientStop(WithAlpha(ui.Background.Color, .86), .2),
                new GradientStop(WithAlpha(ui.Background.Color, .5), .31),
                new GradientStop(WithAlpha(ui.Background.Color, .35), .5),
                new GradientStop(WithAlpha(ui.Background.Color, .4), .66),
                new GradientStop(WithAlpha(ui.Background.Color, .84), .76),
                new GradientStop(WithAlpha(ui.Background.Color, .9), 1)
            }
        };
        Paint();
        veil.AttachedToVisualTree += (_, _) => { Paint(); ui.PaletteChanged += Paint; };
        veil.DetachedFromVisualTree += (_, _) => ui.PaletteChanged -= Paint;
        return Layer(bitmap, veil, content, HorizontalAlignment.Left);
    }

    private static Panel Layer(Bitmap bitmap, Control veil, Control content, HorizontalAlignment focus)
    {
        var picture = new Image
        {
            Source = bitmap, Stretch = Stretch.UniformToFill, IsHitTestVisible = false,
            HorizontalAlignment = focus, VerticalAlignment = VerticalAlignment.Center
        };
        return new Panel { ClipToBounds = true, Children = { picture, veil, content } };
    }

    private static Color WithAlpha(Color color, double alpha) => Color.FromArgb((byte)Math.Round(alpha * 255), color.R, color.G, color.B);

    private static Bitmap? Load(string resource)
    {
        if (cache.TryGetValue(resource, out var cached))
            return cached;
        using var stream = typeof(Backdrop).Assembly.GetManifestResourceStream(resource);
        if (stream is null)
            return null;
        var bitmap = new Bitmap(stream);
        cache[resource] = bitmap;
        return bitmap;
    }
}
