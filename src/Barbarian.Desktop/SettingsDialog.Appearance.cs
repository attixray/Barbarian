using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Controls.Templates;
using Avalonia.Layout;
using Avalonia.Media;
using Barbarian.Core;

namespace Barbarian.Desktop;

internal sealed partial class SettingsDialog
{
    private Control AppearancePage()
    {
        var state = ui.Settings;
        var appearance = DesktopUi.Vertical(5);
        appearance.Children.Add(ui.Heading(ui.T("Appearance", "Megjelenés")));
        var modeLabel = ui.T("Appearance mode", "Megjelenési mód");
        var mode = Options(modeLabel, Enum.GetValues<AppTheme>(), state.Theme, value =>
        {
            var caption = value switch
            {
                AppTheme.Light => ui.T("Light", "Világos"),
                AppTheme.Dark => ui.T("Dark", "Sötét"),
                _ => ui.T("System", "Rendszer")
            };
            return (caption, ui.Text(caption));
        }, value =>
        {
            state.Theme = value;
            owner.RefreshPreferences();
        });

        var accentLabel = ui.T("Accent color", "Kiemelőszín");
        var accentCaption = ui.Muted(AccentName(state.AccentColor));
        var accent = Options(accentLabel, Enum.GetValues<AppAccent>(), state.AccentColor, value =>
        {
            var name = AccentName(value);
            var swatch = new Ellipse
            {
                Width = 15, Height = 15, Fill = new SolidColorBrush(ui.AccentPreview(value)),
                Stroke = ui.Border, StrokeThickness = 1, VerticalAlignment = VerticalAlignment.Center
            };
            if (value != AppAccent.System)
                return (name, swatch);
            var system = DesktopUi.Horizontal(5);
            system.Children.Add(swatch);
            system.Children.Add(ui.Text(name));
            system.AttachedToVisualTree += (_, _) => ui.PaletteChanged += RefreshSwatch;
            system.DetachedFromVisualTree += (_, _) => ui.PaletteChanged -= RefreshSwatch;
            void RefreshSwatch() => ((SolidColorBrush)swatch.Fill!).Color = ui.AccentPreview(value);
            RefreshSwatch();
            return (name, system);
        }, value =>
        {
            state.AccentColor = value;
            accentCaption.Text = AccentName(value);
            owner.RefreshPreferences();
        }, new Thickness(5, 6));

        var intensityLabel = ui.T("Color intensity", "Színerősség");
        var intensity = Options(intensityLabel, Enum.GetValues<AccentIntensity>(), state.ColorIntensity, value =>
        {
            var caption = value switch
            {
                AccentIntensity.High => ui.T("High", "Élénk"),
                AccentIntensity.Low => ui.T("Low", "Visszafogott"),
                _ => ui.T("Mid", "Közepes")
            };
            return (caption, ui.Text(caption));
        }, value =>
        {
            state.ColorIntensity = value;
            owner.RefreshPreferences();
        });

        var fontLabel = ui.T("Font size", "Betűméret");
        var font = ui.Choice(fontLabel, new[] { 12, 14, 16, 18 }, state.FontSize, value => value.ToString());
        font.MinWidth = 72;
        font.SelectionChanged += (_, _) =>
        {
            state.FontSize = DesktopUi.Value(font, state.FontSize);
            owner.RefreshPreferences();
            Refresh();
        };

        appearance.Children.Add(AppearanceRow(modeLabel, mode));
        appearance.Children.Add(AppearanceRow(accentLabel, accent, accentCaption));
        appearance.Children.Add(AppearanceRow(intensityLabel, intensity));
        var backgroundLabel = ui.T("Background image", "Háttérkép");
        var backgroundCaption = ui.Muted(Backdrop.Name(ui, state.Background));
        var background = Options(backgroundLabel, Backdrop.Choices, state.Background, value =>
        {
            var name = Backdrop.Name(ui, value);
            if (Backdrop.Picture(value) is not { } picture)
            {
                var text = ui.Text(name);
                text.HorizontalAlignment = HorizontalAlignment.Center;
                text.VerticalAlignment = VerticalAlignment.Center;
                return (name, new Border { MinWidth = 52, Height = 34, Padding = new Thickness(6, 0), Child = text });
            }
            var thumbnail = new Border
            {
                Width = 52, Height = 34, CornerRadius = new CornerRadius(3), ClipToBounds = true,
                Child = new Image { Source = picture, Stretch = Stretch.UniformToFill }
            };
            return (name, thumbnail);
        }, value =>
        {
            state.Background = value;
            backgroundCaption.Text = Backdrop.Name(ui, value);
            owner.RefreshPreferences();
        }, new Thickness(3));

        appearance.Children.Add(AppearanceRow(fontLabel, font));
        appearance.Children.Add(AppearanceRow(backgroundLabel, background, backgroundCaption));
        return CloseablePage(appearance);
    }

    private string AccentName(AppAccent value) => value switch
    {
        AppAccent.Green => ui.T("Green", "Zöld"),
        AppAccent.Orange => ui.T("Orange", "Narancs"),
        AppAccent.Blue => ui.T("Blue", "Kék"),
        AppAccent.Teal => ui.T("Teal", "Türkiz"),
        AppAccent.Purple => ui.T("Purple", "Lila"),
        AppAccent.Pink => ui.T("Pink", "Rózsaszín"),
        AppAccent.Gray => ui.T("Gray", "Szürke"),
        _ => ui.T("System", "Rendszer")
    };

    private Control AppearanceRow(string label, Control input, TextBlock? hint = null)
    {
        var caption = DesktopUi.Vertical(2);
        caption.VerticalAlignment = VerticalAlignment.Center;
        caption.Children.Add(ui.Text(label));
        if (hint is not null)
            caption.Children.Add(hint);
        var row = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), ColumnSpacing = 8, Children = { caption } };
        DesktopUi.Add(row, input, 0, 1);
        return new Border
        {
            Child = row, BorderBrush = ui.Border, BorderThickness = new Thickness(0, 0, 0, 1),
            Padding = new Thickness(0, 3, 0, 5)
        };
    }

    private Control Options<T>(string label, T[] values, T active, Func<T, (string Name, Control Content)> describe,
        Action<T> select, Thickness? padding = null) where T : struct, Enum
    {
        var options = new ListBox
        {
            ItemsPanel = new FuncTemplate<Panel?>(() => DesktopUi.Horizontal(2)),
            Padding = new Thickness(2),
            BorderBrush = ui.Border,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(5),
            Background = ui.Surface,
            VerticalAlignment = VerticalAlignment.Center
        };
        foreach (var value in values)
        {
            var (name, content) = describe(value);
            var item = new ListBoxItem { Content = content, Padding = padding ?? new Thickness(9, 4) };
            DesktopUi.Describe(item, name);
            options.Items.Add(item);
        }

        options.SelectedIndex = Array.IndexOf(values, active);
        DesktopUi.Describe(options, label);
        options.SelectionChanged += (_, _) =>
        {
            if (options.SelectedIndex >= 0)
                select(values[options.SelectedIndex]);
        };
        return options;
    }
}
