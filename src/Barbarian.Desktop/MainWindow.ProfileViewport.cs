using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Barbarian.Core;

namespace Barbarian.Desktop;

public sealed partial class MainWindow
{
    private ScrollViewer? profileScroll;
    private Grid? mainLayout;
    private Grid? compactLogHeader;

    /// <summary>Lines of build output that stay visible below the profile list when the log is expanded.</summary>
    private const int MinimumLogLines = 2;

    /// <summary>A handle under the profile list. Dragging it snaps the list to show a whole number of rows.</summary>
    private Control CreateProfileResizeGrip()
    {
        var line = new Border
        {
            Width = 40, Height = 3, CornerRadius = new CornerRadius(2), Background = ui.Secondary,
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Opacity = .55
        };
        var grip = new Border
        {
            Height = 10, Margin = new Thickness(0, -7, 0, -5), Background = Brushes.Transparent,
            Cursor = new Cursor(StandardCursorType.SizeNorthSouth), Child = line
        };
        var label = Localize("Resize saved profiles", "Mentett profilok átméretezése");
        DesktopUi.Describe(grip, label, Details(label, Localize(
            "Drag to choose how many profiles are visible. Double-click to show all.",
            "Húzással állítható, hány profil látszik. Dupla kattintással mind látszik.")));

        double? startY = null;
        double startHeight = 0;
        grip.PointerEntered += (_, _) => line.Background = ui.Accent;
        grip.PointerExited += (_, _) => { if (startY is null) line.Background = ui.Secondary; };
        grip.PointerPressed += (_, e) =>
        {
            if (!e.GetCurrentPoint(grip).Properties.IsLeftButtonPressed || profileScroll is null)
                return;
            e.Handled = true;
            if (e.ClickCount == 2)
            {
                SetVisibleProfiles(Math.Max(1, rows.Count));
                SaveSession();
                return;
            }
            startY = e.GetPosition(this).Y;
            startHeight = profileScroll.Bounds.Height;
            e.Pointer.Capture(grip);
        };
        grip.PointerMoved += (_, e) =>
        {
            if (startY is not { } origin)
                return;
            SetVisibleProfiles(NearestProfileCount(startHeight + e.GetPosition(this).Y - origin));
        };
        void Finish()
        {
            if (startY is null)
                return;
            startY = null;
            line.Background = grip.IsPointerOver ? ui.Accent : ui.Secondary;
            SaveSession();
        }
        grip.PointerReleased += (_, e) =>
        {
            e.Pointer.Capture(null);
            Finish();
        };
        grip.PointerCaptureLost += (_, _) => Finish();
        return grip;
    }

    private void SetVisibleProfiles(int count)
    {
        count = Math.Clamp(count, 1, UserSettings.MaxVisibleProfiles);
        if (count == Settings.VisibleProfiles)
            return;
        Settings.VisibleProfiles = count;
        ApplyProfileViewport();
    }

    private int NearestProfileCount(double height)
    {
        if (ProfileExtent(1) <= 0)
            return Settings.VisibleProfiles;
        var best = 1;
        for (var count = 2; count <= UserSettings.MaxVisibleProfiles; count++)
        {
            if (Math.Abs(ProfileExtent(count) - height) < Math.Abs(ProfileExtent(best) - height))
                best = count;
        }
        return best;
    }

    /// <summary>
    /// Sizes the list area to the chosen number of rows, up to 12, even with fewer profiles; further rows scroll.
    /// </summary>
    private void ApplyProfileViewport()
    {
        if (profileScroll is null)
            return;
        var count = Math.Clamp(Settings.VisibleProfiles, 1, UserSettings.MaxVisibleProfiles);
        var extent = ProfileExtent(count);
        // Before the first layout pass rows have no size yet, so estimate from the font size.
        var wanted = extent > 0 ? extent : EstimatedProfileExtent(count);
        if (AvailableProfileHeight() is { } available && extent > 0 && extent > available)
        {
            // Show as many whole rows as fit above the log, at least one, and scroll the rest.
            var fitting = 1;
            while (fitting < count && ProfileExtent(fitting + 1) <= available)
                fitting++;
            wanted = ProfileExtent(fitting);
        }
        if (Math.Abs(profileScroll.Height - wanted) > .5 || double.IsNaN(profileScroll.Height))
            profileScroll.Height = wanted;
    }

    /// <summary>
    /// How tall the profile list may be so the build log below keeps its header and, when expanded,
    /// a couple of output lines; the list scrolls beyond that. Null before the first layout pass.
    /// </summary>
    private double? AvailableProfileHeight()
    {
        if (profileScroll is not { Bounds.Height: > 0 } scroll || logPanel is not { } log || compactLogHeader is not { } header
            || mainLayout is not { Bounds.Height: > 0 } layout || layout.RowDefinitions.Count != 5)
            return null;
        // The log row takes what is left, so measure what the log needs instead of what it got.
        var logNeeds = log.Padding.Top + log.Padding.Bottom + log.BorderThickness.Top + log.BorderThickness.Bottom
            + header.DesiredSize.Height
            + (Settings.LogExpanded ? compactLog.ChromeHeight + compactLog.ConsoleHeight(MinimumLogLines) : 0);
        var others = 0.0;
        foreach (var index in new[] { 0, 1, 2, 4 })
            others += layout.RowDefinitions[index].ActualHeight;
        var spacing = layout.RowSpacing * (layout.RowDefinitions.Count - 1);
        return scroll.Bounds.Height + layout.Bounds.Height - others - spacing - logNeeds;
    }

    /// <summary>The height of <paramref name="count"/> rows; rows beyond the saved profiles use their average pitch.</summary>
    private double ProfileExtent(int count)
    {
        if (rows.Count == 0 || rows[^1].Border.Bounds.Height <= 0)
            return 0;
        var last = rows[^1].Border;
        var all = last.Bounds.Bottom + last.Margin.Bottom;
        if (count <= rows.Count)
        {
            var row = rows[count - 1].Border;
            return row.Bounds.Bottom + row.Margin.Bottom;
        }
        return all + (count - rows.Count) * all / rows.Count;
    }

    private double EstimatedProfileExtent(int count) => Math.Max(1, count) * (Settings.FontSize + 28);
}
