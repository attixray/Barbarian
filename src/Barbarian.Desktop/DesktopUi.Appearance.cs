using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Styling;
using Avalonia.Themes.Fluent;
using Avalonia.Threading;
using Barbarian.Core;

namespace Barbarian.Desktop;

internal sealed partial class DesktopUi
{
    internal Color AccentPreview(AppAccent accent) => AccentBase(accent, true);

    private static Color AccentBase(AppAccent accent, bool dark) => accent switch
    {
        AppAccent.Green => Color.Parse(dark ? "#4BD983" : "#166B40"),
        AppAccent.Blue => Color.Parse(dark ? "#72B0FA" : "#205EB0"),
        AppAccent.Teal => Color.Parse(dark ? "#4BD7C9" : "#126D63"),
        AppAccent.Purple => Color.Parse(dark ? "#B09AF4" : "#6542A2"),
        AppAccent.Pink => Color.Parse(dark ? "#F48BA8" : "#9F365A"),
        AppAccent.Gray => Color.Parse(dark ? "#CCCCD4" : "#585964"),
        AppAccent.System => Application.Current?.PlatformSettings?.GetColorValues().AccentColor1
            ?? Color.Parse(dark ? "#72B0FA" : "#205EB0"),
        _ => Color.Parse(dark ? "#FF994F" : "#A54512")
    };

    private void UpdateAccent(bool dark)
    {
        var accent = EffectiveAccent(dark);
        Accent.Color = accent;
        var luminance = Luminance(accent);
        AccentText.Color = luminance > 0.179 ? Colors.Black : Colors.White;
        var tint = Settings.ColorIntensity switch
        {
            AccentIntensity.High => 1.4,
            AccentIntensity.Low => .55,
            _ => 1.0
        };
        TitleBar.Color = Mix(Background.Color, accent, tint * (dark ? .10 : .13));
        Selected.Color = Mix(Surface.Color, accent, tint * (dark ? .15 : .12));
        UpdateGlass();

        if (Application.Current?.Styles.OfType<FluentTheme>().FirstOrDefault() is { } fluent)
        {
            ApplyFluentAccent(fluent, ThemeVariant.Light, EffectiveAccent(false));
            ApplyFluentAccent(fluent, ThemeVariant.Dark, EffectiveAccent(true));
        }
    }

    private const double GlassOpacity = .8;

    private void UpdateGlass()
    {
        var alpha = Settings.Background == BackgroundImage.None ? 1 : GlassOpacity;
        GlassSurface.Color = Translucent(Surface.Color, alpha);
        GlassSelected.Color = Translucent(Selected.Color, alpha);
        GlassConsole.Color = Translucent(Console.Color, alpha);

        static Color Translucent(Color color, double alpha) => Color.FromArgb((byte)Math.Round(alpha * 255), color.R, color.G, color.B);
    }

    private Color EffectiveAccent(bool dark)
    {
        var accent = AccentBase(Settings.AccentColor, dark);
        var hsl = accent.ToHsl();
        var saturation = Settings.ColorIntensity switch
        {
            AccentIntensity.High => hsl.S + (1 - hsl.S) * .55,
            AccentIntensity.Low => hsl.S * .5,
            _ => hsl.S
        };
        if (Settings.AccentColor != AppAccent.Gray)
            accent = new HslColor(1, hsl.H, saturation, hsl.L).ToRgb();

        // Keep accent icons and outlines legible against surfaces for very light or dark system colors.
        var limit = dark ? .28 : .23;
        while (dark ? Luminance(accent) < limit : Luminance(accent) > limit)
            accent = Mix(accent, dark ? Colors.White : Colors.Black, .18);
        return accent;
    }

    private static void ApplyFluentAccent(FluentTheme theme, ThemeVariant variant, Color color)
    {
        if (theme.Palettes.TryGetValue(variant, out var palette) && palette.Accent != color)
            palette.Accent = color;
    }

    private void WatchSystemAccent(Window window)
    {
        if (window.PlatformSettings is not { } platform)
            return;

        void Changed(object? sender, PlatformColorValues values)
        {
            Dispatcher.UIThread.Post(() =>
            {
                UpdatePalette(window.ActualThemeVariant);
            });
        }
        platform.ColorValuesChanged += Changed;
        window.Closed += (_, _) => platform.ColorValuesChanged -= Changed;
    }

    private static double Luminance(Color color)
    {
        static double Linear(byte channel)
        {
            var value = channel / 255.0;
            return value <= .04045 ? value / 12.92 : Math.Pow((value + .055) / 1.055, 2.4);
        }
        return .2126 * Linear(color.R) + .7152 * Linear(color.G) + .0722 * Linear(color.B);
    }

    private static Color Mix(Color from, Color to, double amount)
    {
        byte Blend(byte a, byte b) => (byte)Math.Round(a + (b - a) * amount);
        return Color.FromRgb(Blend(from.R, to.R), Blend(from.G, to.G), Blend(from.B, to.B));
    }
}
