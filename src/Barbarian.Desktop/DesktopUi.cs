using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Platform.Storage;
using Avalonia.Styling;
using Barbarian.Core;

namespace Barbarian.Desktop;

internal sealed partial class DesktopUi(UserSettings settings)
{
    internal UserSettings Settings { get; } = settings;
    internal event Action? AppearanceChanged;
    internal event Action? PaletteChanged;
    internal SolidColorBrush Background { get; } = new();
    internal SolidColorBrush TitleBar { get; } = new();
    internal SolidColorBrush Surface { get; } = new();
    internal SolidColorBrush Foreground { get; } = new();
    internal SolidColorBrush Secondary { get; } = new();
    internal SolidColorBrush ProfileNameHint { get; } = new();
    internal SolidColorBrush Border { get; } = new();
    internal SolidColorBrush Accent { get; } = new();
    internal SolidColorBrush AccentText { get; } = new();
    internal SolidColorBrush Selected { get; } = new();
    internal SolidColorBrush Console { get; } = new();
    /// <summary>Row and console fills that let a chosen background picture show through slightly; opaque without one.</summary>
    internal SolidColorBrush GlassSurface { get; } = new();
    internal SolidColorBrush GlassSelected { get; } = new();
    internal SolidColorBrush GlassConsole { get; } = new();
    internal SolidColorBrush Warning { get; } = new();
    internal SolidColorBrush Error { get; } = new();
    internal SolidColorBrush Detail { get; } = new();
    internal SolidColorBrush BuildArrow { get; } = new();
    internal SolidColorBrush PlayGreen { get; } = new();
    internal SolidColorBrush VisualStudio { get; } = new();

    internal string T(string en, string hu) => DesktopText.Localize(Settings, en, hu);

    internal void ApplyAppearance()
    {
        if (Application.Current is { } app)
        {
            app.RequestedThemeVariant = Settings.Theme switch
            {
                AppTheme.Dark => ThemeVariant.Dark,
                AppTheme.Light => ThemeVariant.Light,
                _ => ThemeVariant.Default
            };
            UpdatePalette(app.ActualThemeVariant);
        }

        AppearanceChanged?.Invoke();
    }

    internal void UpdatePalette(ThemeVariant theme)
    {
        var dark = theme == ThemeVariant.Dark;
        Paint(Background, dark, "#252525", "#F3F2F0");
        Paint(Surface, dark, "#303030", "#FAF9F8");
        Paint(Foreground, dark, "#ECEAE8", "#242322");
        Paint(Secondary, dark, "#C2BDB8", "#5A534E");
        Paint(ProfileNameHint, dark, "#929292", "#626262");
        Paint(Border, dark, "#645C56", "#BEB5AF");
        UpdateAccent(dark);
        Paint(Console, dark, "#252525", "#FAF9F8");
        Paint(Warning, dark, "#EAC36B", "#795300");
        Paint(Error, dark, "#FF8982", "#AF2935");
        Paint(Detail, dark, "#BDB7B1", "#59544F");
        Paint(BuildArrow, dark, "#89D7FA", "#00699A");
        Paint(PlayGreen, dark, "#94EC8D", "#148032");
        Paint(VisualStudio, dark, "#C69CF1", "#65379E");
        UpdateGlass();
        PaletteChanged?.Invoke();

        static void Paint(SolidColorBrush brush, bool dark, string darkValue, string lightValue)
            => brush.Color = Color.Parse(dark ? darkValue : lightValue);
    }

    internal void Initialize(Window window)
    {
        window.Background = Background;
        window.Foreground = Foreground;
        window.FontSize = Settings.FontSize;
        window.ExtendClientAreaToDecorationsHint = true;
        window.ExtendClientAreaChromeHints = ExtendClientAreaChromeHints.NoChrome;
        EventHandler change = (_, _) => UpdatePalette(window.ActualThemeVariant);
        window.ActualThemeVariantChanged += change;
        if (window is MainWindow)
            WatchSystemAccent(window);
        void SizeChanged() => window.FontSize = Settings.FontSize;
        AppearanceChanged += SizeChanged;
        window.Closed += (_, _) =>
        {
            AppearanceChanged -= SizeChanged;
            window.ActualThemeVariantChanged -= change;
        };
    }

    internal Control Shell(Window window, string title, Control body, Button? extra = null,
        bool resizable = false, string? version = null)
    {
        window.Title = title;
        var shell = new Grid { RowDefinitions = new RowDefinitions("Auto,*") };
        var bar = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("*,Auto"),
            Background = TitleBar,
            Height = 43
        };
        var heading = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 10,
            Margin = new Thickness(14, 0, 0, 0),
            VerticalAlignment = VerticalAlignment.Center,
            Children = { Icon("Brand", Accent, 23), Text(title, 17, FontWeight.SemiBold) }
        };
        if (!string.IsNullOrEmpty(version))
        {
            var versionLabel = Muted(version);
            versionLabel.FontSize = 11;
            heading.Children.Add(versionLabel);
        }
        heading.IsHitTestVisible = false;
        var dragArea = new Border { Background = Brushes.Transparent, Child = heading };
        dragArea.PointerPressed += (_, e) =>
        {
            if (!e.GetCurrentPoint(dragArea).Properties.IsLeftButtonPressed)
                return;
            if (e.ClickCount == 2 && resizable)
                ToggleMaximize(window);
            else
                window.BeginMoveDrag(e);
        };
        bar.Children.Add(dragArea);

        var actions = Horizontal(4);
        actions.Margin = new Thickness(0, 3, 5, 3);
        if (extra is not null)
        {
            extra.Margin = new Thickness(0, 0, 12, 0);
            actions.Children.Add(extra);
        }

        if (resizable)
        {
            actions.Children.Add(CaptionButton("Minimize", T("Minimize window", "Ablak kis méretre állítása"),
                () => window.WindowState = WindowState.Minimized));
            var maximize = CaptionButton("Maximize", T("Maximize or restore window", "Ablak teljes méretre állítása vagy visszaállítása"),
                () => ToggleMaximize(window));
            void RefreshMaximize() => maximize.Content = Icon(window.WindowState == WindowState.Maximized ? "Restore" : "Maximize", Foreground);
            void WindowChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
            {
                if (e.Property == Window.WindowStateProperty)
                    RefreshMaximize();
            }
            maximize.AttachedToVisualTree += (_, _) => { RefreshMaximize(); window.PropertyChanged += WindowChanged; };
            maximize.DetachedFromVisualTree += (_, _) => window.PropertyChanged -= WindowChanged;
            actions.Children.Add(maximize);
        }

        actions.Children.Add(CaptionButton("Close", T("Close window", "Ablak bezárása"), window.Close));
        Add(bar, actions, 0, 1);
        shell.Children.Add(bar);
        Add(shell, body, 1);
        return new Border { BorderBrush = Border, BorderThickness = new Thickness(1), Child = shell };
    }

    private Button CaptionButton(string glyph, string label, Action click)
    {
        var button = IconButton(glyph, label, click);
        button.Background = Brushes.Transparent;
        button.BorderThickness = new Thickness(0);
        return button;
    }

    private static void ToggleMaximize(Window window)
        => window.WindowState = window.WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;

    internal TextBlock Text(string text, double? size = null, FontWeight? weight = null)
    {
        var block = new TextBlock { Text = text, Foreground = Foreground, VerticalAlignment = VerticalAlignment.Center };
        if (size is { } fontSize)
            block.FontSize = fontSize;
        if (weight is { } fontWeight)
            block.FontWeight = fontWeight;
        return block;
    }

    internal TextBlock Heading(string text) => Text(text, Settings.FontSize + 4, FontWeight.SemiBold);

    internal TextBlock Muted(string text)
    {
        var block = Text(text);
        block.Foreground = Secondary;
        return block;
    }

    internal TextBlock FullText(string text)
    {
        var block = Text(text);
        block.TextTrimming = TextTrimming.CharacterEllipsis;
        Describe(block, text);
        return block;
    }

    internal static void Describe(Control control, string name, string? tooltip = null)
    {
        AutomationProperties.SetName(control, name);
        if (string.IsNullOrEmpty(tooltip))
            tooltip = name;
        AutomationProperties.SetHelpText(control, tooltip);
        ToolTip.SetTip(control, tooltip);
        ToolTip.SetShowOnDisabled(control, true);
    }

    internal Button Button(string label, Action? clicked = null, bool primary = false)
    {
        var button = new Button
        {
            Content = label,
            VerticalAlignment = VerticalAlignment.Center,
            Padding = new Thickness(12, 5)
        };
        if (primary)
        {
            button.Background = Accent;
            button.Foreground = AccentText;
        }

        Describe(button, label);
        if (clicked is not null)
            button.Click += (_, _) => clicked();
        return button;
    }

    internal Button IconButton(string glyph, string name, Action? clicked = null, IBrush? color = null)
    {
        var button = new Button
        {
            Content = glyph == "Build" ? BuildIcon() : Icon(glyph, color ?? Foreground),
            Width = 36,
            Height = 31,
            Padding = new Thickness(5),
            HorizontalContentAlignment = HorizontalAlignment.Center,
            VerticalContentAlignment = VerticalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };
        Describe(button, name);
        if (clicked is not null)
            button.Click += (_, _) => clicked();
        return button;
    }

    internal Button PlayButton(Func<LaunchTarget> resolve)
    {
        var button = IconButton("Play", T("Launch product", "Termék indítása"), color: PlayGreen);
        ToolTip.AddToolTipOpeningHandler(button, (_, _) =>
        {
            var description = AutomationProperties.GetHelpText(button);
            var modified = ProductModifiedTime(resolve());
            ToolTip.SetTip(button, modified is null ? description : $"{description}{Environment.NewLine}{modified}");
        });
        return button;
    }

    private string? ProductModifiedTime(LaunchTarget target)
    {
        if (!target.IsAvailable || target.Path is null)
            return null;

        var file = new FileInfo(target.Path);
        if (!file.Exists)
            return null;
        var modified = file.LastWriteTimeUtc;
        var age = DateTime.UtcNow - modified;
        var minutes = (long)Math.Abs(age.TotalMinutes);
        var relative = minutes == 0 ? T("just now", "épp most")
            : age < TimeSpan.Zero ? T(minutes == 1 ? "in 1 minute" : $"in {minutes} minutes", $"{minutes} perc múlva")
            : T(minutes == 1 ? "1 minute ago" : $"{minutes} minutes ago", $"{minutes} perce");
        return $"{T("Modified", "Módosítva")}: {modified.ToLocalTime():G} ({relative})";
    }

    internal Button CopyButton(Window owner, string name, Func<string?> getText)
    {
        var button = IconButton("Copy", name);
        button.Click += async (_, _) => await CopyText(owner, button, getText());
        return button;
    }

    private async Task CopyText(Window owner, ContentControl button, string? text)
    {
        if (text is null || owner.Clipboard is not { } clipboard)
            return;
        try
        {
            await clipboard.SetTextAsync(text);
            button.Content = Icon("Check", Accent);
            await Task.Delay(900);
            button.Content = Icon("Copy", Foreground);
        }
        catch (Exception ex)
        {
            await Notice(owner, T("Clipboard unavailable", "A vágólap nem érhető el"), ex.Message);
        }
    }

    internal static void Add(Grid grid, Control control, int row, int column = 0, int span = 1)
    {
        Grid.SetRow(control, row);
        Grid.SetColumn(control, column);
        Grid.SetColumnSpan(control, span);
        grid.Children.Add(control);
    }

    internal static StackPanel Horizontal(double spacing = 8) =>
        new() { Orientation = Orientation.Horizontal, Spacing = spacing };

    internal static StackPanel Vertical(double spacing = 8) => new() { Spacing = spacing };

    internal static CheckBox Check(string text, bool initial)
    {
        var check = new CheckBox { Content = text, IsChecked = initial };
        Describe(check, text);
        return check;
    }

    internal static TextBox Entry(string label, string? value = null, bool readOnly = false)
    {
        var field = new TextBox { Text = value, IsReadOnly = readOnly, HorizontalAlignment = HorizontalAlignment.Stretch };
        Describe(field, label, value);
        return field;
    }

    internal ComboBox Choice<T>(string label, IEnumerable<T> items, T value, Func<T, string> display,
        Func<T, string>? tooltip = null)
    {
        var textTemplate = new FuncDataTemplate<string>((text, _) => new TextBlock
        {
            Text = text,
            Foreground = Foreground,
            TextAlignment = TextAlignment.Left,
            TextTrimming = TextTrimming.CharacterEllipsis,
            VerticalAlignment = VerticalAlignment.Center
        });
        var options = items.Select(item =>
        {
            var text = display(item);
            var option = new ComboBoxItem
            {
                Content = text,
                ContentTemplate = textTemplate,
                Tag = item,
                HorizontalContentAlignment = HorizontalAlignment.Left
            };
            Describe(option, text, tooltip?.Invoke(item));
            return option;
        }).ToArray();
        var box = new ComboBox
        {
            ItemsSource = options,
            SelectedItem = options.FirstOrDefault(item => item.Tag is T tag && EqualityComparer<T>.Default.Equals(tag, value)),
            SelectionBoxItemTemplate = textTemplate,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Left
        };
        Describe(box, label);
        return box;
    }

    internal static T Value<T>(ComboBox box, T fallback)
        => box.SelectedItem is ComboBoxItem { Tag: T value } ? value : fallback;

    internal StackPanel Footer(params Button[] buttons)
    {
        var panel = Horizontal();
        panel.HorizontalAlignment = HorizontalAlignment.Right;
        foreach (var button in buttons)
            panel.Children.Add(button);
        return panel;
    }

    internal Grid Form() => new()
    {
        ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"),
        ColumnSpacing = 10,
        RowSpacing = 7
    };

    internal void Field(Grid grid, string label, Control field, Control? action = null)
    {
        var row = grid.RowDefinitions.Count;
        grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        var caption = Text(label);
        caption.Margin = new Thickness(0, 0, 12, 0);
        Add(grid, caption, row);
        Add(grid, field, row, 1, action is null ? 2 : 1);
        if (action is not null)
            Add(grid, action, row, 2);
    }

    internal Window Dialog(Window owner, string title, double width, bool resizable = false)
    {
        var dialog = new Window
        {
            Width = width,
            MinWidth = Math.Min(460, width),
            SizeToContent = SizeToContent.Height,
            MaxHeight = Math.Max(390, owner.Bounds.Height * .94),
            CanResize = resizable,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            ShowInTaskbar = false,
            Icon = owner.Icon
        };
        Initialize(dialog);
        return dialog;
    }

    internal Task<bool> Question(Window owner, string title, string message, string accept, string? cancel = null)
    {
        var dialog = Dialog(owner, title, 470);
        var content = Vertical(18);
        content.Margin = new Thickness(18);
        var details = Text(message);
        details.TextWrapping = TextWrapping.Wrap;
        var acceptButton = Button(accept, () => dialog.Close(true), true);
        var cancelButton = Button(cancel ?? T("Cancel", "Mégse"), () => dialog.Close(false));
        cancelButton.IsCancel = true;
        content.Children.Add(details);
        content.Children.Add(Footer(cancelButton, acceptButton));
        dialog.Content = Shell(dialog, title, content);
        return dialog.ShowDialog<bool>(owner);
    }

    internal Task Notice(Window owner, string title, string message)
    {
        var dialog = Dialog(owner, title, 550);
        var content = Vertical(16);
        content.Margin = new Thickness(18);
        var details = Entry(title, message, true);
        details.TextWrapping = TextWrapping.Wrap;
        details.AcceptsReturn = true;
        details.MaxHeight = 230;
        var ok = Button(T("OK", "OK"), dialog.Close, true);
        ok.IsDefault = true;
        ok.IsCancel = true;
        content.Children.Add(details);
        content.Children.Add(Footer(ok));
        dialog.Content = Shell(dialog, title, content);
        return dialog.ShowDialog(owner);
    }

    internal async Task<string?> PickFolder(Window owner, string title)
    {
        var result = await owner.StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions { Title = title });
        return result.FirstOrDefault()?.TryGetLocalPath();
    }

    internal async Task<string?> PickFile(Window owner, string title, string pattern, string? folder = null)
    {
        var provider = owner.StorageProvider;
        var options = new FilePickerOpenOptions
        {
            Title = title,
            FileTypeFilter = [new FilePickerFileType(title) { Patterns = [pattern] }]
        };
        if (folder is not null && Directory.Exists(folder))
            options.SuggestedStartLocation = await provider.TryGetFolderFromPathAsync(folder);
        var result = await provider.OpenFilePickerAsync(options);
        return result.FirstOrDefault()?.TryGetLocalPath();
    }

}
