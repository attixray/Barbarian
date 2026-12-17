using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Barbarian.Core;

namespace Barbarian.Desktop;

public sealed partial class MainWindow : Window
{
    private const double DefaultWidth = 766;
    private const double LegacyDefaultWidth = 1160;

    private readonly SettingsStore store;
    private readonly BuildRunner runner;
    private readonly IDesktopIntegration integration;
    private readonly DesktopUi ui;
    private readonly DispatcherTimer timer;
    private readonly BuildLogView compactLog;
    private readonly ContentControl repos = new();
    private readonly ContentControl worktreeChoices = new();
    private readonly StackPanel profileRows = new();
    private readonly TextBox version;
    private readonly Button versionCopy;
    private readonly Button pins;
    private readonly Button editManifest;
    private readonly Button revealWorktree;
    private readonly Button copyWorktreePath;
    private readonly Button gitUi;
    private readonly Button cleanup;
    private readonly Button runCurrent;
    private readonly Button playCurrent;
    private readonly CheckBox autoLaunchCurrent;
    private readonly Button toggleLog;
    private readonly Button expandLog;
    private readonly TextBlock lastStatus;
    private readonly TextBlock cleanupStatus;
    private readonly ContentControl statusIcon = new();
    private string? error;
    private bool shutdown;
    private WindowBounds? restoreBounds;
    private bool updatingTheme;

    public UserSettings Settings { get; }
    public event Action? PreferencesChanged;
    public event Action? ExitRequested;

    public MainWindow(UserSettings settings, SettingsStore store, BuildRunner runner, IDesktopIntegration integration)
    {
        Settings = settings;
        this.store = store;
        this.runner = runner;
        this.integration = integration;
        ui = new DesktopUi(settings);
        ui.Initialize(this);
        ui.ApplyAppearance();
        Width = DefaultWidth;
        Height = 670;
        MinWidth = 540;
        MinHeight = 430;
        WindowStartupLocation = WindowStartupLocation.Manual;
        ApplyBounds();

        version = DesktopUi.Entry(Localize("Suite version", "Suite-verzió"), readOnly: true);
        versionCopy = ui.CopyButton(this, Localize("Copy Suite version", "A Suite-verzió másolása"), () => catalog?.Version);
        pins = ui.Button(Localize("Pinned versions…", "Rögzített verziók…"));
        pins.Click += async (_, _) => await OpenPinsAsync();
        editManifest = ui.IconButton("Edit", Localize("Edit suite.yaml", "A suite.yaml szerkesztése"));
        editManifest.Click += async (_, _) => await EditManifestAsync();
        revealWorktree = ui.IconButton("Folder", Localize("Reveal in File Explorer", "Megnyitás a Fájlkezelőben"));
        copyWorktreePath = ui.CopyButton(this, Localize("Copy worktree path", "Munkafa útvonalának másolása"), () => worktree?.Path);
        revealWorktree.Click += async (_, _) => await RevealWorktreeAsync();
        gitUi = ui.IconButton("Git", Localize("Open in Git UI", "Megnyitás a Git-kliensben"));
        gitUi.Click += async (_, _) => await OpenGitAsync();
        cleanup = ui.IconButton("Broom", Localize("Worktree maintenance", "Munkafa karbantartása"), OpenCleanupMenu);
        runCurrent = ui.Button(Localize("Run current settings", "Jelenlegi beállítások futtatása"));
        runCurrent.HorizontalAlignment = HorizontalAlignment.Stretch;
        runCurrent.Click += async (_, _) => await RunAsync(Settings.WorkingSettings, CurrentName());
        playCurrent = ui.PlayButton(() => ResolveProduct(Settings.WorkingSettings));
        playCurrent.Click += async (_, _) => await LaunchProductAsync(Settings.WorkingSettings);
        autoLaunchCurrent = new CheckBox { IsChecked = Settings.LaunchWhenFinished };
        autoLaunchCurrent.IsCheckedChanged += (_, _) => SetLaunchWhenFinished(autoLaunchCurrent.IsChecked == true);
        toggleLog = ui.Button("", ToggleLog);
        expandLog = ui.IconButton("Expand", Localize("Open build log window", "Buildnapló megnyitása külön ablakban"),
            () => ShowLog(latestRun));
        expandLog.Margin = new Thickness(4);
        compactLog = new BuildLogView(ui, this, true, firstError => ShowLog(latestRun, firstError));
        lastStatus = ui.FullText("");
        cleanupStatus = ui.FullText("");
        repository = Settings.ActiveRepository;
        error = store.LoadError;

        profileRows.SizeChanged += (_, _) => ApplyProfileViewport();
        SizeChanged += (_, _) => ApplyProfileViewport();
        RefreshLayout();
        runner.RunStarted += RunStarted;
        runner.RunFinished += RunFinished;
        Activated += (_, _) =>
        {
            RefreshActions();
            RequestChanges(CheckoutChange.Manifest | CheckoutChange.Worktrees);
        };
        Closing += OnClosing;
        Closed += (_, _) =>
        {
            watcher?.Dispose();
            repositoryChange?.Cancel();
            runner.RunStarted -= RunStarted;
            runner.RunFinished -= RunFinished;
            timer?.Stop();
            compactLog.Dispose();
            foreach (var window in runWindows.Values.ToArray())
                window.Close();
        };
        KeyDown += async (_, e) =>
        {
            if (e.Key == Key.F5 && runCurrent.IsEnabled)
            {
                e.Handled = true;
                await RunAsync(Settings.WorkingSettings, CurrentName());
            }
            else if (e.Key == Key.F && e.KeyModifiers == KeyModifiers.Control)
            {
                if (!Settings.LogExpanded)
                    ToggleLog();
                compactLog.FocusSearch();
                e.Handled = true;
            }
            else if (e.Key == Key.F8)
            {
                e.Handled = true;
                ShowLog(latestRun, firstError: true);
            }
        };

        timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(225) };
        timer.Tick += async (_, _) => await TickAsync();
        timer.Start();
        if (repository is { } initial)
            Dispatcher.UIThread.Post(() => _ = SelectRepositoryAsync(initial, preferOpened: false));
    }

    public string Localize(string english, string hungarian) => ui.T(english, hungarian);

    public void RestoreFromTray(bool showFailure = false)
    {
        if (!IsVisible)
            Show();
        if (WindowState == WindowState.Minimized)
            WindowState = WindowState.Normal;
        Activate();
        Settings.StartHidden = false;
        SaveSession();
        if (showFailure)
            ShowLog(latestRun, firstError: true);
    }

    public Task<bool> ConfirmStopAndExitAsync() =>
        ui.Question(this, Localize("A build is running", "Egy build folyamatban van"),
            Localize("Stop the build and exit Barbarian?", "Leállítja a buildet és kilép a Barbarianból?"),
            Localize("Stop and exit", "Leállítás és kilépés"),
            Localize("Keep running", "Futtatás folytatása"));

    public void ForceClose()
    {
        shutdown = true;
        Close();
    }

    public void SaveSession()
    {
        if (IsVisible && WindowState == WindowState.Normal && Bounds.Width > 0 && Bounds.Height > 0)
            restoreBounds = new WindowBounds(Position.X, Position.Y, Bounds.Width, Bounds.Height)
            {
                UsesCompactLayout = true
            };
        if (restoreBounds is { } bounds)
            Settings.WindowBounds = bounds with { Maximized = WindowState == WindowState.Maximized };
        try
        {
            store.Save(Settings);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            error = $"{Localize("Settings could not be saved", "A beállításokat nem sikerült menteni")} · {ex.Message}";
            RefreshStatus();
        }
    }

    internal void RefreshPreferences()
    {
        updatingTheme = true;
        try
        {
            ui.ApplyAppearance();
            RefreshLayout();
            PersistPreferences();
        }
        finally
        {
            updatingTheme = false;
        }
    }

    private void PersistPreferences()
    {
        SaveSession();
        PreferencesChanged?.Invoke();
    }

    private void ApplyBounds()
    {
        var saved = Settings.WindowBounds;
        var point = saved is null ? default : new PixelPoint((int)saved.X, (int)saved.Y);
        var screen = (saved is null ? null : Screens.ScreenFromPoint(point)) ?? Screens.Primary;
        if (screen is null)
            return;
        var area = screen.WorkingArea;
        var scaling = screen.Scaling;
        var availableWidth = area.Width / scaling;
        var availableHeight = area.Height / scaling;
        MinWidth = Math.Min(MinWidth, availableWidth);
        MinHeight = Math.Min(MinHeight, availableHeight);
        // Pixel rounding may shift the previous default by a fraction of a DIP.
        var savedWidth = saved?.Width ?? DefaultWidth;
        if (saved is { UsesCompactLayout: false } && Math.Abs(savedWidth - LegacyDefaultWidth) <= 1)
            savedWidth = DefaultWidth;
        Width = Math.Clamp(savedWidth, MinWidth, availableWidth);
        Height = Math.Clamp(saved?.Height ?? Height, MinHeight, availableHeight);
        var width = (int)Math.Ceiling(Width * scaling);
        var height = (int)Math.Ceiling(Height * scaling);
        var x = saved is null ? area.X + (area.Width - width) / 2 : (int)saved.X;
        var y = saved is null ? area.Y + (area.Height - height) / 2 : (int)saved.Y;
        Position = new PixelPoint(Math.Clamp(x, area.X, Math.Max(area.X, area.Right - width)),
            Math.Clamp(y, area.Y, Math.Max(area.Y, area.Bottom - height)));
        restoreBounds = new WindowBounds(Position.X, Position.Y, Width, Height) { UsesCompactLayout = true };
        if (saved?.Maximized == true)
            WindowState = WindowState.Maximized;
    }

    private void OnClosing(object? sender, WindowClosingEventArgs e)
    {
        if (shutdown)
            return;
        e.Cancel = true;
        if (Settings.CloseToTray)
        {
            Settings.StartHidden = true;
            SaveSession();
            Hide();
            PreferencesChanged?.Invoke();
        }
        else
        {
            ExitRequested?.Invoke();
        }
    }

    private void RefreshLayout()
    {
        foreach (var control in new Control[] { repos, worktreeChoices, version, versionCopy, editManifest, pins, revealWorktree, copyWorktreePath, gitUi, cleanup,
                     profileRows, runCurrent, autoLaunchCurrent, playCurrent, toggleLog, expandLog, compactLog.Control, lastStatus, cleanupStatus, statusIcon })
            Detach(control);

        var fields = ui.Form();
        var browse = ui.Button(Localize("Browse…", "Tallózás…"));
        browse.Click += async (_, _) => await BrowseRepositoryAsync();
        var repositoryRow = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), ColumnSpacing = 8 };
        repositoryRow.Children.Add(repos);
        DesktopUi.Add(repositoryRow, browse, 0, 1);
        ui.Field(fields, Localize("Repository", "Tároló"), repositoryRow);
        var worktreeRow = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), ColumnSpacing = 8 };
        worktreeRow.Children.Add(worktreeChoices);
        var worktreeActions = DesktopUi.Horizontal(6);
        worktreeActions.Children.Add(revealWorktree);
        worktreeActions.Children.Add(copyWorktreePath);
        worktreeActions.Children.Add(gitUi);
        worktreeActions.Children.Add(cleanup);
        DesktopUi.Add(worktreeRow, worktreeActions, 0, 1);
        ui.Field(fields, Localize("Worktree", "Munkafa"), worktreeRow);
        var versionActions = DesktopUi.Horizontal(6);
        versionActions.Children.Add(versionCopy);
        versionActions.Children.Add(editManifest);
        versionActions.Children.Add(pins);
        pins.Content = Localize("Pinned versions…", "Rögzített verziók…");
        DesktopUi.Describe(pins, pins.Content.ToString()!);
        ui.Field(fields, Localize("Suite version", "Suite-verzió"), version, versionActions);

        var profileHeader = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("*,Auto,*"),
            RowDefinitions = new RowDefinitions("Auto,Auto"), ColumnSpacing = 12
        };
        var heading = ui.Heading(Localize("Saved profiles", "Mentett profilok"));
        heading.TextTrimming = TextTrimming.CharacterEllipsis;
        DesktopUi.Add(profileHeader, heading, 0, 1);
        var modes = CreateRunModeSelector();
        profileHeader.Children.Add(modes);
        var add = ui.Button(Localize("+ New profile", "+ Új profil"));
        var addContent = DesktopUi.Horizontal(5);
        addContent.Children.Add(DesktopUi.Icon("Plus", ui.Foreground, 15));
        addContent.Children.Add(ui.Text(Localize("New profile", "Új profil")));
        add.Content = addContent;
        add.Click += async (_, _) => await EditProfileAsync(null);
        var addArea = new Border
        {
            BorderBrush = ui.Border, BorderThickness = new Thickness(1, 0, 0, 0),
            Padding = new Thickness(12, 0, 0, 0), HorizontalAlignment = HorizontalAlignment.Right, Child = add
        };
        DesktopUi.Add(profileHeader, addArea, 0, 2);
        profileHeader.SizeChanged += (_, e) =>
        {
            var sideWidth = (e.NewSize.Width - heading.DesiredSize.Width) / 2 - profileHeader.ColumnSpacing;
            var selectorWidth = modes.Children.Sum(button => button.DesiredSize.Width);
            var wrap = sideWidth < Math.Max(selectorWidth, addArea.DesiredSize.Width);
            profileHeader.RowSpacing = wrap ? 4 : 0;
            Grid.SetRow(modes, wrap ? 1 : 0);
            Grid.SetColumnSpan(modes, wrap ? 2 : 1);
            Grid.SetRow(addArea, wrap ? 1 : 0);
        };
        profileScroll = new ScrollViewer
        {
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            MaxHeight = EstimatedProfileExtent(Settings.VisibleProfiles),
            Content = profileRows
        };

        var profileSection = new Grid { RowDefinitions = new RowDefinitions("Auto,Auto,Auto"), RowSpacing = 7 };
        profileSection.Children.Add(profileHeader);
        DesktopUi.Add(profileSection, profileScroll, 1);
        DesktopUi.Add(profileSection, CreateProfileResizeGrip(), 2);
        var profileFrame = SectionFrame(profileSection);

        var current = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto,Auto,Auto,Auto"), ColumnSpacing = 6 };
        current.Children.Add(runCurrent);
        var autoLabel = Localize("Launch when finished", "Indítás a build végén");
        autoLaunchCurrent.Content = autoLabel;
        DesktopUi.Describe(autoLaunchCurrent, autoLabel, Localize(
            "Launch the product after a successful build. Applies to the running build and future builds.",
            "A termék indítása sikeres build után. A futó és a következő buildekre is érvényes."));
        DesktopUi.Add(current, autoLaunchCurrent, 0, 1);
        DesktopUi.Add(current, playCurrent, 0, 2);
        var currentEdit = ui.IconButton("Edit", Localize("Edit current settings", "Aktuális beállítások szerkesztése"));
        currentEdit.Click += async (_, _) => await EditProfileAsync(null);
        DesktopUi.Add(current, currentEdit, 0, 3);
        var tools = ui.IconButton("More", Localize("Current settings actions", "Aktuális beállítások műveletei"));
        tools.Flyout = UtilityMenu(() => Settings.WorkingSettings, CurrentName, BariOperation.GenerateSolution, BariOperation.Clean);
        DesktopUi.Add(current, tools, 0, 4);
        var logHeader = compactLogHeader = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        toggleLog.HorizontalAlignment = HorizontalAlignment.Stretch;
        logHeader.Children.Add(toggleLog);
        DesktopUi.Describe(expandLog, Localize("Open build log window", "Buildnapló megnyitása külön ablakban"));
        DesktopUi.Add(logHeader, expandLog, 0, 1);
        var logs = new Grid { RowDefinitions = new RowDefinitions("Auto,*") };
        logs.Children.Add(logHeader);
        DesktopUi.Add(logs, compactLog.Control, 1);
        logPanel = SectionFrame(logs);
        logPanel.SizeChanged += (_, _) => ApplyProfileViewport();

        var status = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*"), ColumnSpacing = 8 };
        status.Children.Add(statusIcon);
        DesktopUi.Add(status, lastStatus, 0, 1);
        var footer = DesktopUi.Vertical(3);
        footer.Children.Add(status);
        footer.Children.Add(cleanupStatus);

        var layout = mainLayout = new Grid
        {
            RowDefinitions = new RowDefinitions("Auto,Auto,Auto,*,Auto"),
            RowSpacing = 8,
            Margin = new Thickness(16, 11)
        };
        layout.Children.Add(fields);
        DesktopUi.Add(layout, profileFrame, 1);
        DesktopUi.Add(layout, current, 2);
        DesktopUi.Add(layout, logPanel, 3);
        DesktopUi.Add(layout, footer, 4);
        var settingsButton = ui.IconButton("Settings", Localize("Settings", "Beállítások"));
        settingsButton.Background = Brushes.Transparent;
        settingsButton.BorderThickness = new Thickness(0);
        settingsButton.Click += async (_, _) => await OpenSettingsAsync(false);
        Content = ui.Shell(this, "Barbarian", Backdrop.Wrap(ui, layout, Settings.Background), settingsButton, resizable: true, version: integration.Version);
        RefreshSelectors();
        RefreshProfileRows();
        RefreshLogExpansion();
        RefreshActions();
        RefreshStatus();
    }

    private Border SectionFrame(Control content) => new()
    {
        Child = content,
        BorderBrush = ui.Border,
        BorderThickness = new Thickness(1),
        CornerRadius = new CornerRadius(5),
        Padding = new Thickness(6, 5),
        ClipToBounds = true
    };

    private static void Detach(Control control)
    {
        switch (control.Parent)
        {
            case Panel panel:
                panel.Children.Remove(control);
                break;
            case ContentControl parent when ReferenceEquals(parent.Content, control):
                parent.Content = null;
                break;
        }
    }

    private async Task OpenSettingsAsync(bool external) =>
        await SettingsDialog.ShowAsync(this, ui, integration, PersistPreferences, external);

    private static bool SamePath(string? first, string? second) => string.Equals(first, second, StringComparison.OrdinalIgnoreCase);
    private static string Details(params string?[] values) => string.Join(Environment.NewLine, values.Where(value => !string.IsNullOrEmpty(value)));
    private static string DetailsInline(params string?[] values) => string.Join(" · ", values.Where(value => !string.IsNullOrEmpty(value)));
}
