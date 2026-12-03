using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Layout;
using Barbarian.Core;

namespace Barbarian.Desktop;

public sealed partial class MainWindow
{
    private StackPanel CreateRunModeSelector()
    {
        var group = DesktopUi.Horizontal(0);
        group.HorizontalAlignment = HorizontalAlignment.Left;
        group.VerticalAlignment = VerticalAlignment.Center;
        DesktopUi.Describe(group, Localize("Run mode", "Futtatási mód"));
        var modes = new[] { BariOperation.Build, BariOperation.Rebuild, BariOperation.Pack };
        foreach (var mode in modes)
        {
            var label = DesktopLabels.Operation(ui, mode);
            var text = ui.Text(label);
            var surface = new Border
            {
                Padding = new Thickness(10, 4), BorderThickness = new Thickness(1),
                CornerRadius = mode switch
                {
                    BariOperation.Build => new CornerRadius(5, 0, 0, 5),
                    BariOperation.Pack => new CornerRadius(0, 5, 5, 0),
                    _ => new CornerRadius(0)
                },
                Child = text
            };
            var button = new RadioButton
            {
                Content = label, GroupName = "RunMode", MinHeight = 30,
                IsChecked = Settings.RunMode == mode,
                Template = new FuncControlTemplate<RadioButton>((_, _) => surface)
            };
            var tip = mode switch
            {
                BariOperation.Pack => Localize("Rebuild, run enabled tests, then package the product.",
                    "Újraépítés, a bekapcsolt tesztek futtatása, majd a termék csomagolása."),
                BariOperation.Rebuild => Localize("Rebuild the product and run enabled tests.",
                    "A termék újraépítése és a bekapcsolt tesztek futtatása."),
                _ => Localize("Build the product and run enabled tests.",
                    "A termék buildelése és a bekapcsolt tesztek futtatása.")
            };
            DesktopUi.Describe(button, label, tip);
            button.IsCheckedChanged += (_, _) =>
            {
                Paint();
                if (button.IsChecked == true && Settings.RunMode != mode)
                {
                    Settings.RunMode = mode;
                    RefreshActions();
                    SaveSession();
                }
            };
            button.PointerEntered += (_, _) => Paint();
            button.PointerExited += (_, _) => Paint();
            button.GotFocus += (_, _) => Paint();
            button.LostFocus += (_, _) => Paint();
            button.KeyDown += (_, e) =>
            {
                if (e.Key is not (Key.Left or Key.Right))
                    return;
                var index = (group.Children.IndexOf(button) + (e.Key == Key.Right ? 1 : -1) + modes.Length) % modes.Length;
                var next = (RadioButton)group.Children[index];
                next.Focus(NavigationMethod.Directional);
                next.IsChecked = true;
                e.Handled = true;
            };
            group.Children.Add(button);
            Paint();

            void Paint()
            {
                var selected = button.IsChecked == true;
                surface.Background = selected ? ui.Accent : button.IsPointerOver ? ui.Selected : ui.Surface;
                text.Foreground = selected ? ui.AccentText : ui.Foreground;
                surface.BorderBrush = button.IsFocused ? text.Foreground : selected ? ui.Accent : ui.Border;
            }
        }
        return group;
    }
}
