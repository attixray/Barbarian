using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Barbarian.Core;

namespace Barbarian.Desktop;

internal sealed class BuildLogView : IDisposable
{
    private readonly DesktopUi ui;
    private readonly Window owner;
    private readonly Action<bool>? expand;
    private readonly SelectableTextBlock output;
    private readonly ScrollViewer scroll;
    private readonly TextBlock empty;
    private readonly TextBlock status;
    private readonly TextBox search;
    private readonly TextBlock searchStatus;
    private readonly CheckBox errors;
    private readonly CheckBox warnings;
    private readonly Button firstError;
    private readonly Button stop;
    private readonly Button copy;
    private readonly Button next;
    private readonly DispatcherTimer timer;
    private readonly int? maximumLines;
    private readonly List<LogLine> rendered = [];
    private bool syncing;
    private int searchFrom;
    private volatile bool pending;
    private BuildRun? run;

    internal Grid Control { get; }

    /// <summary>The height the console needs to show <paramref name="lines"/> lines of output.</summary>
    internal double ConsoleHeight(int lines) => lines * output.FontSize * 1.4 + output.Margin.Top + output.Margin.Bottom;

    /// <summary>The height of everything but the console: the filter toolbar and the status line.</summary>
    internal double ChromeHeight => Control.Children.OfType<Control>().Where(child => Grid.GetRow(child) != 1)
        .Sum(child => child.IsVisible ? child.DesiredSize.Height : 0);

    internal BuildLogView(DesktopUi ui, Window owner, bool compact, Action<bool>? expand = null)
    {
        this.ui = ui;
        this.owner = owner;
        this.expand = expand;
        maximumLines = compact ? 180 : null;
        errors = new CheckBox();
        warnings = new CheckBox();
        errors.IsCheckedChanged += (_, _) => SetFilters();
        warnings.IsCheckedChanged += (_, _) => SetFilters();
        search = new TextBox { MinWidth = 115, MaxWidth = 190, Width = 152 };
        search.TextChanged += (_, _) =>
        {
            searchFrom = 0;
            searchStatus?.SetCurrentValue(TextBlock.TextProperty, "");
        };
        search.KeyDown += (_, e) =>
        {
            if (e.Key != Key.Enter)
                return;
            SearchNext();
            e.Handled = true;
        };
        searchStatus = ui.Muted("");
        next = ui.IconButton("Right", ui.T("Find next", "Következő találat"), SearchNext);
        firstError = ui.IconButton("Error", ui.T("First error", "Első hiba"), FocusFirstError);
        stop = ui.Button("", () => run?.Stop());
        copy = ui.CopyButton(owner, ui.T("Copy log", "Napló másolása"), () => run?.Log.GetVisibleText());
        var toolbar = new WrapPanel { Margin = new Thickness(compact ? 6 : 8, 3), Orientation = Orientation.Horizontal };
        foreach (var item in new Control[] { errors, warnings, search, next, firstError, copy, stop, searchStatus })
        {
            item.Margin = new Thickness(2, 1, compact ? 4 : 7, 1);
            toolbar.Children.Add(item);
        }

        output = new SelectableTextBlock
        {
            FontFamily = new FontFamily("Cascadia Mono, Consolas, monospace"),
            Foreground = ui.Foreground,
            SelectionBrush = ui.Accent,
            SelectionForegroundBrush = ui.AccentText,
            Margin = new Thickness(10, 7),
            TextWrapping = TextWrapping.NoWrap
        };
        empty = ui.Muted("");
        empty.Margin = new Thickness(11, 10);
        empty.VerticalAlignment = VerticalAlignment.Top;
        scroll = new ScrollViewer
        {
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Background = compact ? ui.GlassConsole : ui.Console,
            Content = output
        };

        status = ui.Muted("");
        status.Margin = new Thickness(10, 4);
        status.TextTrimming = TextTrimming.CharacterEllipsis;
        Control = new Grid { RowDefinitions = new RowDefinitions("Auto,*,Auto") };
        Control.Children.Add(toolbar);
        var console = new Grid { Children = { scroll, empty } };
        DesktopUi.Add(Control, console, 1);
        DesktopUi.Add(Control, status, 2);
        timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(150) };
        timer.Tick += (_, _) =>
        {
            if (pending)
            {
                pending = false;
                RefreshLines();
            }

            RefreshStatus();
        };
        ui.AppearanceChanged += RefreshAppearance;
        ui.PaletteChanged += output.InvalidateVisual;
        RefreshAppearance();
        timer.Start();
    }

    internal void UseRun(BuildRun? value)
    {
        if (ReferenceEquals(run, value))
            return;
        if (run is not null)
            run.Log.Changed -= LogChanged;
        run = value;
        if (run is not null)
            run.Log.Changed += LogChanged;
        rendered.Clear();
        output.Inlines?.Clear();
        output.SelectionStart = 0;
        output.SelectionEnd = 0;
        searchStatus.Text = "";
        searchFrom = 0;
        RefreshLines();
        RefreshStatus();
    }

    private void LogChanged() => pending = true;

    private void RefreshAppearance()
    {
        output.FontSize = ui.Settings.FontSize;
        search.Watermark = ui.T("Find in log", "Keresés a naplóban");
        DesktopUi.Describe(search, search.Watermark);
        DesktopUi.Describe(output, ui.T("Build output", "Build kimenet"));
        DesktopUi.Describe(next, ui.T("Find next", "Következő találat"));
        DesktopUi.Describe(firstError, ui.T("First error", "Első hiba"));
        DesktopUi.Describe(copy, ui.T("Copy log", "Napló másolása"));
        var stopLabel = ui.T("Stop build", "Build leállítása");
        var stopContent = DesktopUi.Horizontal(6);
        stopContent.Children.Add(DesktopUi.Icon("Stop", ui.Accent, 12));
        stopContent.Children.Add(ui.Text(stopLabel));
        stop.Content = stopContent;
        DesktopUi.Describe(stop, stopLabel);
        RefreshLines();
        RefreshStatus();
    }

    private void SetFilters()
    {
        if (!syncing)
        {
            run?.Log.SetFilters(errors.IsChecked == true, warnings.IsChecked == true);
            RefreshLines();
        }
    }

    private void RefreshLines()
    {
        var snapshot = run?.Log.Snapshot(maximumLines);
        syncing = true;
        errors.IsChecked = snapshot?.ShowErrors ?? false;
        warnings.IsChecked = snapshot?.ShowWarnings ?? false;
        var errorLabel = ui.T("Errors", "Hibák");
        var warningLabel = ui.T("Warnings", "Figyelmeztetések");
        errors.Content = $"{errorLabel} ({snapshot?.ErrorCount ?? 0})";
        warnings.Content = $"{warningLabel} ({snapshot?.WarningCount ?? 0})";
        DesktopUi.Describe(errors, errors.Content.ToString()!, ui.T("Show errors and their details", "Hibák és részleteik megjelenítése"));
        DesktopUi.Describe(warnings, warnings.Content.ToString()!, ui.T("Show warnings and their details", "Figyelmeztetések és részleteik megjelenítése"));
        syncing = false;

        empty.Text = run is null
            ? ui.T("No build has started.", "Még nem indult build.")
            : snapshot?.ShowErrors == true || snapshot?.ShowWarnings == true
                ? ui.T("No lines match the selected filters.", "Egyetlen sor sem felel meg a kiválasztott szűrőknek.")
                : ui.T("Waiting for build output…", "Várakozás a build kimenetére…");
        IReadOnlyList<LogLine> lines = snapshot?.Lines ?? [];
        empty.IsVisible = lines.Count == 0;
        firstError.IsEnabled = snapshot?.ErrorCount > 0;
        copy.IsEnabled = lines.Count != 0;
        var inlines = output.Inlines!;
        var samePrefix = rendered.Count <= lines.Count
            && (rendered.Count == 0 || rendered[0].Index == lines[0].Index
                && rendered[^1].Index == lines[rendered.Count - 1].Index);
        if (samePrefix && rendered.Count == lines.Count)
            return;

        var follow = scroll.Offset.Y >= scroll.Extent.Height - scroll.Viewport.Height - 24
            && output.SelectionStart == output.SelectionEnd;
        if (!samePrefix)
        {
            output.SelectionStart = 0;
            output.SelectionEnd = 0;
            inlines.Clear();
            rendered.Clear();
            searchFrom = 0;
        }

        for (var index = rendered.Count; index < lines.Count; index++)
        {
            var line = lines[index];
            if (index != 0 && lines[index - 1].Terminator.Length == 0)
                inlines.Add(new Run(Environment.NewLine));
            inlines.Add(new Run(line.Text + line.Terminator)
            {
                Foreground = line.Severity switch
                {
                    LogSeverity.Warning => ui.Warning,
                    LogSeverity.Error => ui.Error,
                    LogSeverity.Detail => ui.Detail,
                    _ => ui.Foreground
                }
            });
            rendered.Add(line);
        }

        if (follow)
        {
            Dispatcher.UIThread.Post(() =>
            {
                if (output.SelectionStart == output.SelectionEnd)
                    scroll.ScrollToEnd();
            }, DispatcherPriority.Background);
        }
    }

    private void RefreshStatus()
    {
        stop.IsEnabled = run?.Outcome == BuildOutcome.Running;
        stop.Opacity = stop.IsEnabled ? 1 : .55;
        if (run is null)
        {
            status.Text = "";
            status.IsVisible = false;
            return;
        }

        var exit = run.ExitCode is { } code ? $" · {ui.T("Exit code", "Kilépési kód")} {code}" : "";
        var snapshot = run.Context;
        status.IsVisible = true;
        status.Text = $"{Outcome(ui, run.Outcome)} · {snapshot.ProfileName} · {DesktopLabels.Operation(ui, snapshot.Settings.Operation)} · {run.Elapsed:hh\\:mm\\:ss}{exit}";
        DesktopUi.Describe(status, status.Text, $"{status.Text}\n{snapshot.Plan.WorkingDirectory}\n{ui.CommandPreview(snapshot.Plan)}");
    }

    internal static string Outcome(DesktopUi ui, BuildOutcome outcome) => outcome switch
    {
        BuildOutcome.Running => ui.T("Running", "Folyamatban"),
        BuildOutcome.Succeeded => ui.T("Succeeded", "Sikeres"),
        BuildOutcome.Failed => ui.T("Failed", "Sikertelen"),
        BuildOutcome.Canceled => ui.T("Canceled", "Megszakítva"),
        _ => ""
    };

    internal void FocusSearch()
    {
        search.Focus();
        search.SelectAll();
    }

    internal void FocusFirstError()
    {
        if (run is null)
            return;
        var snapshot = run.Log.Snapshot();
        if (snapshot.ShowWarnings && !snapshot.ShowErrors)
            run.Log.SetFilters(true, true);
        RefreshLines();
        var index = rendered.FindIndex(line => line.Index == snapshot.FirstErrorIndex);
        if (index >= 0)
            Select(index, 0, rendered[index].Text.Length);
        else if (snapshot.FirstErrorIndex is not null)
            expand?.Invoke(true);
    }

    private void SearchNext()
    {
        var query = search.Text;
        if (string.IsNullOrEmpty(query))
        {
            search.Focus();
            return;
        }

        var selectedEnd = searchFrom;
        var offset = 0;
        (int Line, int Offset)? first = null;
        for (var index = 0; index < rendered.Count; index++)
        {
            var text = rendered[index].Text;
            var match = text.IndexOf(query, StringComparison.OrdinalIgnoreCase);
            if (match >= 0)
                first ??= (index, match);
            var start = Math.Clamp(selectedEnd - offset, 0, text.Length);
            if (offset + text.Length >= selectedEnd)
            {
                match = text.IndexOf(query, start, StringComparison.OrdinalIgnoreCase);
                if (match >= 0)
                {
                    Select(index, match, query.Length);
                    return;
                }
            }

            offset += RenderedLength(index);
        }

        if (first is { } found)
            Select(found.Line, found.Offset, query.Length);
        else
            searchStatus.Text = ui.T("No matches", "Nincs találat");
    }

    private void Select(int line, int offset, int length)
    {
        var start = offset;
        for (var index = 0; index < line; index++)
            start += RenderedLength(index);
        output.Focus();
        output.SelectionStart = start;
        output.SelectionEnd = start + length;
        searchFrom = output.SelectionEnd;
        searchStatus.Text = $"{line + 1}/{rendered.Count}";
        var position = output.TextLayout.HitTestTextPosition(start);
        scroll.Offset = new Vector(Math.Max(0, position.X - 18), Math.Max(0, position.Y - 28));
    }

    private int RenderedLength(int index)
    {
        var line = rendered[index];
        return line.Text.Length + (line.Terminator.Length == 0 && index < rendered.Count - 1
            ? Environment.NewLine.Length : line.Terminator.Length);
    }

    public void Dispose()
    {
        timer.Stop();
        ui.AppearanceChanged -= RefreshAppearance;
        ui.PaletteChanged -= output.InvalidateVisual;
        if (run is not null)
            run.Log.Changed -= LogChanged;
    }
}

internal sealed class RunLogWindow : Window
{
    private readonly DesktopUi ui;
    private readonly BuildRun run;
    private readonly MainWindow main;
    private Button launch = null!;
    private CheckBox launchWhenFinished = null!;
    private readonly BuildLogView view;

    internal RunLogWindow(MainWindow owner, DesktopUi ui, BuildRun run)
    {
        this.ui = ui;
        this.run = run;
        main = owner;
        Activated += (_, _) => RefreshLaunchControls();
        Width = 1010;
        Height = 670;
        MinWidth = 570;
        MinHeight = 340;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Icon = owner.Icon;
        ui.Initialize(this);
        view = new BuildLogView(ui, this, false);
        view.UseRun(run);
        ui.AppearanceChanged += Refresh;
        Closed += (_, _) =>
        {
            ui.AppearanceChanged -= Refresh;
            view.Dispose();
        };
        KeyDown += (_, e) =>
        {
            if (e.Key == Key.F8)
            {
                view.FocusFirstError();
                e.Handled = true;
            }
            else if (e.Key == Key.F && e.KeyModifiers == KeyModifiers.Control)
            {
                view.FocusSearch();
                e.Handled = true;
            }
        };
        Refresh();
    }

    private void Refresh()
    {
        var context = run.Context;
        var title = $"{ui.T("Build log", "Buildnapló")} · {context.ProfileName}";
        var heading = DesktopUi.Vertical(6);
        heading.Margin = new Thickness(12, 9);
        heading.Children.Add(ui.FullText($"{context.ProfileName} · {DesktopLabels.Operation(ui, context.Settings.Operation)} · {context.Settings.Product} · {context.Settings.Goal} · {context.StartedAt.ToLocalTime():g}"));
        heading.Children.Add(ui.FullText($"{context.Plan.WorkingDirectory} · {context.Branch}"));
        var command = DesktopUi.Entry(ui.CommandLabel, ui.CommandPreview(context.Plan), true);
        var tools = DesktopUi.Horizontal();
        tools.Children.Add(ui.CopyCommandButton(this, () => context.Plan));
        var folder = Path.Combine(context.Plan.WorkingDirectory, "target", context.Settings.Product);
        var openFolder = ui.Button(ui.T("Open output folder", "Kimeneti mappa megnyitása"));
        DesktopUi.Describe(openFolder, openFolder.Content!.ToString()!, folder + Environment.NewLine +
            ui.T("Select the product executable if it exists.", "Ha létezik a termék EXE-je, az Intéző kijelöli."));
        openFolder.Click += async (_, _) =>
        {
            try
            {
                ExternalTools.OpenOutputFolder(context.ResolveProduct(), folder);
            }
            catch (Exception ex)
            {
                await ui.Notice(this, ui.T("Cannot open output folder", "A kimeneti mappa nem nyitható meg"), ex.Message);
            }
        };
        tools.Children.Add(openFolder);
        var actions = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), ColumnSpacing = 8, Children = { command } };
        DesktopUi.Add(actions, tools, 0, 1);
        heading.Children.Add(actions);
        if (context.BuildsProduct)
        {


            launch = ui.PlayButton(context.ResolveProduct);
            launch.Click += async (_, _) => await main.LaunchRunProductAsync(run);
            var autoLabel = ui.T("Launch when finished", "Indítás a build végén");
            launchWhenFinished = new CheckBox { Content = autoLabel, IsChecked = run.LaunchWhenFinished };
            DesktopUi.Describe(launchWhenFinished, autoLabel, ui.T(
                "Launch the product after all steps succeed. Remember this choice for future builds.",
                "Minden lépés sikere után elindítja a terméket. A választást a következő buildekhez is megjegyzi."));
            launchWhenFinished.IsCheckedChanged += (_, _) =>
                main.SetLaunchWhenFinished(launchWhenFinished.IsChecked == true, run);
            var productActions = DesktopUi.Horizontal(8);
            productActions.Children.Add(launch);
            productActions.Children.Add(launchWhenFinished);
            heading.Children.Add(productActions);
            RefreshLaunchControls();
        }
        var grid = new Grid { RowDefinitions = new RowDefinitions("Auto,*"), Children = { heading } };
        if (view.Control.Parent is Panel old)
            old.Children.Remove(view.Control);
        DesktopUi.Add(grid, view.Control, 1);
        Content = ui.Shell(this, title, grid, resizable: true);
    }

    internal void RefreshLaunchControls()
    {
        if (!run.Context.BuildsProduct)
            return;
        var running = run.Outcome == BuildOutcome.Running;
        var target = run.Context.ResolveProduct();
        launch.IsEnabled = !running && target.IsAvailable && !main.IsCleaning(run);
        launchWhenFinished.IsChecked = run.LaunchWhenFinished;
        launchWhenFinished.IsEnabled = running && target.Issue is LaunchIssue.None or LaunchIssue.FileMissing;
        var label = ui.T("Launch product", "Termék indítása");
        DesktopUi.Describe(launch, label, string.Join("\n", new[] { label, target.Path,
            running ? ui.T("Available after the build finishes.", "A build befejezése után érhető el.")
                : DesktopLabels.LaunchIssueText(ui, target.Issue) }.Where(s => !string.IsNullOrEmpty(s))));
    }

    internal void ShowFirstError() => view.FocusFirstError();
}
