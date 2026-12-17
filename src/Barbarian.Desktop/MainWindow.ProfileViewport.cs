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
        if (rows.Count == 0)
            return Settings.VisibleProfiles;
        var best = 1;
        for (var count = 2; count <= rows.Count; count++)
        {
            if (Math.Abs(ProfileExtent(count) - height) < Math.Abs(ProfileExtent(best) - height))
                best = count;
        }

        // Dragging past the last row keeps a larger choice, so profiles added later stay visible.
        return best == rows.Count && height > ProfileExtent(best) ? Math.Max(best, Settings.VisibleProfiles) : best;
    }

    /// <summary>Limits the list to the chosen number of rows; any further rows scroll.</summary>
    private void ApplyProfileViewport()
    {
        if (profileScroll is null)
            return;
        var count = Math.Clamp(Settings.VisibleProfiles, 1, Math.Max(1, rows.Count));
        var extent = rows.Count == 0 ? 0 : ProfileExtent(count);
        // Before the first layout pass rows have no size yet, so estimate from the font size.
        profileScroll.MaxHeight = extent > 0 ? extent : EstimatedProfileExtent(count);
    }

    private double ProfileExtent(int count)
    {
        var last = rows[Math.Min(count, rows.Count) - 1].Border;
        return last.Bounds.Height <= 0 ? 0 : last.Bounds.Bottom + last.Margin.Bottom;
    }

    private double EstimatedProfileExtent(int count) => Math.Max(1, count) * (Settings.FontSize + 28);
}
