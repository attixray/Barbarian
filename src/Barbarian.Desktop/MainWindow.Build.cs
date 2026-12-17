using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Barbarian.Core;

namespace Barbarian.Desktop;

public sealed partial class MainWindow
{
    private sealed record ProfileRow(BuildProfile Profile, Border Border, Control Check, Button Name,
        TextBlock Values, Button Build, Button Play, Button Solution, Button Copy, Button More);

    private readonly Dictionary<Guid, RunLogWindow> runWindows = [];
    private readonly List<ProfileRow> rows = [];
    private Border? logPanel;
    private BuildRun? latestRun;

    private void RefreshProfileRows()
    {
        rows.Clear();
        profileRows.Children.Clear();
        if (Settings.Profiles.Count == 0)
        {
            var empty = ui.Muted(Localize("No saved profiles", "Nincsenek mentett profilok"));
            empty.Margin = new Thickness(11, 6);
            profileRows.Children.Add(empty);
        }

        foreach (var profile in Settings.Profiles)
        {
            var build = ui.IconButton("Build", DesktopLabels.Operation(ui, Settings.RunMode));
            build.Click += async (_, _) => await RunAsync(profile.Settings, profile.Name);
            var play = ui.PlayButton(() => ResolveProduct(profile.Settings));
            play.Click += async (_, _) => await LaunchProductAsync(profile.Settings);
            var solution = ui.IconButton("VS", Localize("Open in Visual Studio", "Megnyitás a Visual Studióban"), color: ui.VisualStudio);
            solution.Click += async (_, _) => await GenerateAndOpenSolutionAsync(profile);
            var copy = ui.CopyCommandButton(this, () => CommandPlan(profile.Settings));
            var more = ProfileMenu(profile);
            var nameText = ui.Text(profile.Name);
            nameText.TextWrapping = TextWrapping.Wrap;
            var values = ui.Muted("");
            values.TextAlignment = TextAlignment.Right;
            values.TextWrapping = TextWrapping.Wrap;
            var name = new Button
            {
                Content = new ProfileRowLabel(nameText, values),
                HorizontalAlignment = HorizontalAlignment.Stretch,
                HorizontalContentAlignment = HorizontalAlignment.Stretch,
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Padding = new Thickness(3, 5)
            };
            var actions = DesktopUi.Horizontal(5);
            foreach (var button in new Control[] { build, play, solution, copy, more })
                actions.Children.Add(button);
            var check = DesktopUi.Icon("Check", ui.Accent, 15);
            check.Margin = new Thickness(9, 0);
            var line = new Grid
            {
                ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"),
                ColumnSpacing = 5,
                MinHeight = Settings.FontSize + 21,
                Margin = new Thickness(1, 1, 5, 1)
            };
            line.Children.Add(check);
            DesktopUi.Add(line, name, 0, 1);
            DesktopUi.Add(line, actions, 0, 2);

            var row = new Border { Child = line, CornerRadius = new CornerRadius(4), Margin = new Thickness(0, 0, 0, 3) };
            row.AddHandler(Button.ClickEvent, (_, _) =>
            {
                if (Settings.WorkingSettings == profile.Settings)
                    return;
                Settings.WorkingSettings = profile.Settings;
                SaveSession();
                RefreshActions();
            }, handledEventsToo: true);
            profileRows.Children.Add(row);
            rows.Add(new ProfileRow(profile, row, check, name, values, build, play, solution, copy, more));
        }

        ApplyProfileViewport();
    }

    private void RefreshActions()
    {
        foreach (var window in runWindows.Values)
            window.RefreshLaunchControls();

        var active = worktree?.Path ?? "";
        var worktreeReady = worktree is { IsAvailable: true } && Directory.Exists(active);
        var busyHere = maintenance.ContainsKey(active);
        RefreshCheckoutActions(active, worktreeReady);
        var maintenanceIssue = busyHere ? MaintenanceIssue(active) : null;

        var current = Effective(Settings.WorkingSettings, Settings.RunMode);
        var launchTarget = ResolveProduct(current);
        var playLabel = Localize("Launch product", "Termék indítása");
        DesktopUi.Describe(playCurrent, playLabel, Details(playLabel, launchTarget.Path,
            DesktopLabels.LaunchIssueText(ui, launchTarget.Issue), maintenanceIssue));
        playCurrent.IsEnabled = worktreeReady && launchTarget.IsAvailable && !busyHere;
        var workingIssue = RunIssue(current);
        var runLabel = Localize("Run current settings", "Jelenlegi beállítások futtatása");
        var runDescription = ui.FullText(DetailsInline(runLabel, DesktopLabels.Operation(ui, current.Operation), current.Product, current.Goal));
        var runContent = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*"), ColumnSpacing = 9 };
        runContent.Children.Add(ui.BuildIcon(14));
        DesktopUi.Add(runContent, runDescription, 0, 1);
        runCurrent.Content = runContent;
        runCurrent.IsEnabled = workingIssue.Length == 0;
        DesktopUi.Describe(runCurrent, runLabel, Details(runLabel, active, ui.CommandPreview(CommandPlan(current)), workingIssue));

        foreach (var row in rows)
        {
            var settings = Effective(row.Profile.Settings, Settings.RunMode);
            var matches = settings.ProfileEquals(current);
            row.Check.Opacity = matches ? 1 : 0;
            row.Border.BorderBrush = matches ? ui.Accent : ui.Border;
            row.Border.BorderThickness = new Thickness(matches ? 4 : 1, 1, 1, 1);
            row.Border.Background = matches ? ui.GlassSelected : ui.GlassSurface;
            var buildIssue = RunIssue(settings);
            var product = ResolveProduct(settings);
            var solution = ExternalTools.ResolveSolution(active, settings);
            var operation = DesktopLabels.Operation(ui, settings.Operation);
            var command = ui.CommandPreview(CommandPlan(settings));
            var context = Details(row.Profile.Name, settings.Product, settings.Goal, worktree?.Path, command,
                product.Path, DesktopLabels.LaunchIssueText(ui, product.Issue), buildIssue);
            row.Values.Text = DetailsInline(settings.Product, settings.Goal);
            DesktopUi.Describe(row.Name, row.Profile.Name, context);
            DesktopUi.Describe(row.Build, operation, Details(operation, command, active, buildIssue));
            row.Build.IsEnabled = buildIssue.Length == 0;
            var launch = Localize("Launch product", "Termék indítása");
            DesktopUi.Describe(row.Play, launch, Details(launch, product.Path, DesktopLabels.LaunchIssueText(ui, product.Issue), maintenanceIssue));
            row.Play.IsEnabled = worktreeReady && product.IsAvailable && !busyHere;
            var vs = Localize("Open in Visual Studio", "Megnyitás a Visual Studióban");
            var generation = SolutionGenerationSettings(settings);
            var generationIssue = RunIssue(generation);
            var pathIssue = solution.Issue is LaunchIssue.None or LaunchIssue.FileMissing
                ? "" : DesktopLabels.LaunchIssueText(ui, solution.Issue);
            var autoSelect = settings.SolutionVariant == BariSolutionVariant.Automatic && string.IsNullOrWhiteSpace(settings.SolutionOverride);
            var destination = autoSelect && !solution.IsAvailable
                ? Localize("Prefer the generated solution with tests.", "A generált tesztes megoldás az elsődleges.")
                : solution.Path;
            DesktopUi.Describe(row.Solution, vs, Details(
                Localize("Regenerate the solution, then open it in Visual Studio.", "Megoldás újragenerálása, majd megnyitása a Visual Studióban."),
                active, destination, generationIssue, pathIssue));
            row.Solution.IsEnabled = generationIssue.Length == 0 && pathIssue.Length == 0;
            ui.DescribeCommandCopy(row.Copy, Details(command, active,
                DesktopLabels.BuildIssueText(ui, BuildAvailability.Check(catalog, worktree?.Path, Settings.BariPath, settings))));
            DesktopUi.Describe(row.More, Localize("Profile actions", "Profilműveletek"),
                Details(row.Profile.Name, Localize("Launch the product, run a build, open the output or terminal, or manage this profile.", "Termékindítás, build futtatása, kimenet vagy terminál megnyitása és profilkezelés.")));
        }
    }

    private BuildSettings Effective(BuildSettings settings, BariOperation operation)
    {
        var effective = operation is BariOperation.Clean or BariOperation.GenerateSolution
            ? settings with { Operation = operation }
            : settings.ForRunMode(operation);
        return string.IsNullOrWhiteSpace(effective.Goal) && catalog?.DefaultGoal is { } goal
            ? effective with { Goal = goal } : effective;
    }

    private string CurrentName()
        => Settings.Profiles.FirstOrDefault(profile => Effective(profile.Settings, BariOperation.Build)
            .ProfileEquals(Effective(Settings.WorkingSettings, BariOperation.Build)))?.Name
            ?? Localize("Current settings", "Jelenlegi beállítások");

    private BariBuildPlan CommandPlan(BuildSettings settings)
        => BariInvocation.CreatePlan(Settings.BariPath, worktree?.Path ?? "", Effective(settings, Settings.RunMode));

    private LaunchTarget ResolveProduct(BuildSettings settings)
        => ExternalTools.ResolveProduct(worktree?.Path ?? "", settings,
            catalog?.Products.FirstOrDefault(product => product.Name == settings.Product));

    private string RunIssue(BuildSettings settings)
    {
        if (runner.ActiveRun is not null)
            return Localize("A build is already running.", "Egy build már folyamatban van.");
        if (worktree is { IsAvailable: false })
            return DesktopLabels.BuildIssueText(ui, BuildIssue.MissingWorktree);
        if (worktree is { } active && maintenance.ContainsKey(active.Path))
            return Localize("Cleanup is running in this worktree.", "Ebben a munkafában éppen tisztítás fut.");
        return DesktopLabels.BuildIssueText(ui, BuildAvailability.Check(catalog, worktree?.Path, Settings.BariPath, settings));
    }

    private async Task<BuildRun?> RunAsync(BuildSettings settings, string profileName, BariOperation? operation = null)
    {
        var effective = Effective(settings, operation ?? Settings.RunMode);
        var current = worktree;
        var issue = RunIssue(effective);
        if (issue.Length != 0)
        {
            await ui.Notice(this, Localize("Cannot start build", "A build nem indítható"), issue);
            return null;
        }

        if (effective.Operation is BariOperation.Rebuild or BariOperation.Clean or BariOperation.Pack
            && !await ui.Question(this, DesktopLabels.Operation(ui, effective.Operation),
                Details(Localize("The cleanup runs across this entire checkout, including outputs of other products. Continue?",
                    "A tisztítás az egész munkafát érinti, a többi termék kimenetét is. Folytatja?"), current?.Path),
                DesktopLabels.Operation(ui, effective.Operation)))
            return null;

        if (current is null)
            return null;
        try
        {
            var plan = BariInvocation.CreatePlan(Settings.BariPath, current.Path, effective);
            return runner.Start(plan, profileName, effective,
                current.Branch ?? (current.Commit.Length == 0 ? null : current.Commit),
                catalog?.Products.FirstOrDefault(product => product.Name == effective.Product));
        }
        catch (Exception ex)
        {
            await ui.Notice(this, Localize("Cannot start build", "A build nem indítható"), ex.Message);
            return null;
        }
    }

    internal int AddImportedProfiles(IEnumerable<BuildProfile> selected)
    {
        var previous = Settings.Profiles;
        var ids = previous.Select(profile => profile.Id).ToHashSet();
        var additions = selected.Where(profile => ids.Add(profile.Id)).ToList();
        if (additions.Count == 0)
            return 0;
        ReplaceProfiles([.. previous, .. additions]);
        return additions.Count;
    }

    private void ReplaceProfiles(List<BuildProfile> next)
    {
        var previous = Settings.Profiles;
        Settings.Profiles = next;
        try
        {
            store.Save(Settings);
        }
        catch
        {
            Settings.Profiles = previous;
            throw;
        }
        RefreshProfileRows();
        RefreshActions();
    }

    private Button ProfileMenu(BuildProfile profile)
    {
        var more = ui.IconButton("More", Localize("Profile actions", "Profilműveletek"));
        var editLabel = Localize("Edit profile", "Profil szerkesztése");
        var deleteLabel = Localize("Delete profile", "Profil törlése");
        var edit = new MenuItem { Header = editLabel, Icon = DesktopUi.Icon("Edit", ui.Foreground, 16) };
        var delete = new MenuItem { Header = deleteLabel, Icon = DesktopUi.Icon("Delete", ui.Error, 16) };
        DesktopUi.Describe(edit, editLabel, Details(editLabel, profile.Name));
        DesktopUi.Describe(delete, deleteLabel, Details(deleteLabel, profile.Name));
        edit.Click += async (_, _) => await EditProfileAsync(profile);
        delete.Click += async (_, _) =>
        {
            if (!await ui.Question(this, deleteLabel,
                Localize($"Delete the saved profile “{profile.Name}”?", $"Törli a(z) „{profile.Name}” mentett profilt?"),
                Localize("Delete", "Törlés")))
                return;
            var remaining = Settings.Profiles.ToList();
            if (!remaining.Remove(profile))
                return;
            try
            {
                ReplaceProfiles(remaining);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                await ui.Notice(this, Localize("Could not save profiles", "A profilok mentése sikertelen"), ex.Message);
            }
        };
        var menu = UtilityMenu(() => profile.Settings, () => profile.Name,
            BariOperation.Build, BariOperation.Rebuild, BariOperation.Clean, BariOperation.Pack, BariOperation.GenerateSolution);
        var launchLabel = Localize("Launch product", "Termék indítása");
        var launch = new MenuItem { Header = launchLabel, Icon = DesktopUi.Icon("Play", ui.PlayGreen, 16) };
        launch.Click += async (_, _) => await LaunchProductAsync(profile.Settings);
        menu.Items.Insert(0, new Separator());
        menu.Items.Insert(0, launch);
        var revealLabel = Localize("Reveal in File Explorer", "Megjelenítés a Fájlkezelőben");
        var reveal = new MenuItem { Header = revealLabel, Icon = DesktopUi.Icon("Folder", ui.Foreground, 16) };
        menu.Opening += (_, _) =>
        {
            var target = ResolveProduct(profile.Settings);
            var active = worktree?.Path ?? "";
            var busy = maintenance.ContainsKey(active);
            launch.IsEnabled = worktree is { IsAvailable: true } && target.IsAvailable && !busy;
            DesktopUi.Describe(launch, launchLabel, Details(launchLabel, target.Path,
                DesktopLabels.LaunchIssueText(ui, target.Issue), busy ? MaintenanceIssue(active) : null));
            reveal.IsEnabled = target.IsAvailable;
            DesktopUi.Describe(reveal, revealLabel, Details(profile.Name, target.Path, DesktopLabels.LaunchIssueText(ui, target.Issue)));
        };
        reveal.Click += async (_, _) =>
        {
            var target = ResolveProduct(profile.Settings);
            await LaunchAsync(() => ExternalTools.OpenOutputFolder(target),
                Localize("Cannot open output folder", "A kimeneti mappa nem nyitható meg"), target.Path);
        };
        menu.Items.Add(reveal);
        AddProfileTerminalItem(menu, profile);
        menu.Items.Add(new Separator());
        menu.Items.Add(edit);
        menu.Items.Add(delete);
        more.Flyout = menu;
        return more;
    }

    private void AddProfileTerminalItem(MenuFlyout menu, BuildProfile profile)
    {
        var shell = Settings.CommandShell;
        var shellName = shell == CommandShell.Cmd ? "CMD" : "PowerShell";
        var label = Localize($"Edit command in {shellName}…", $"Parancs szerkesztése itt: {shellName}…");
        var item = new MenuItem { Header = label };
        menu.Opening += (_, _) =>
        {
            var directory = ExternalTools.ProductOutputDirectory(worktree?.Path, profile.Settings.Product);
            var line = CommandPlan(profile.Settings).TerminalCommand(shell);
            var issue = !Directory.Exists(directory)
                ? Localize("The product output folder does not exist.", "A termék kimeneti mappája nem létezik.")
                : line is null ? Localize("The command cannot be entered as a single editable line.",
                    "A parancs nem írható be egyetlen szerkeszthető sorként.") : null;
            item.IsEnabled = issue is null;
            DesktopUi.Describe(item, label, Details(profile.Name, directory, line, issue ??
                Localize("Edit the command, then press Enter to run it.", "A parancs szerkeszthető. Az Enter indítja el.")));
        };
        item.Click += async (_, _) =>
        {
            var plan = CommandPlan(profile.Settings);
            var directory = ExternalTools.ProductOutputDirectory(plan.WorkingDirectory, profile.Settings.Product);
            if (directory is not null && plan.TerminalCommand(shell) is { } line)
                await LaunchAsync(() => ProfileTerminal.Open(shell, line, directory, plan.WorkingDirectory), label, directory);
        };
        menu.Items.Add(item);
    }

    private MenuFlyout UtilityMenu(Func<BuildSettings> settings, Func<string> name, params BariOperation[] operations)
    {
        var menu = new MenuFlyout();
        foreach (var operation in operations)
        {
            var label = DesktopLabels.Operation(ui, operation);
            var item = new MenuItem { Header = label };
            item.Click += async (_, _) => await RunAsync(settings(), name(), operation);
            menu.Opening += (_, _) =>
            {
                var effective = Effective(settings(), operation);
                var issue = RunIssue(effective);
                item.IsEnabled = issue.Length == 0;
                var plan = BariInvocation.CreatePlan(Settings.BariPath, worktree?.Path ?? "", effective);
                DesktopUi.Describe(item, label, Details(name(), ui.CommandPreview(plan), worktree?.Path, issue));
            };
            menu.Items.Add(item);
        }
        return menu;
    }

    private async Task EditProfileAsync(BuildProfile? profile)
    {
        var result = await ProfileDialog.ShowAsync(this, ui, catalog, worktree?.Path, profile?.Settings ?? Settings.WorkingSettings, profile);
        if (result is null)
            return;
        Settings.WorkingSettings = result.Settings;
        if (result.Profile is { } saved)
        {
            var existing = Settings.Profiles.FindIndex(item => item.Id == saved.Id);
            if (existing < 0)
                Settings.Profiles.Add(saved);
            else
                Settings.Profiles[existing] = saved;
            RefreshProfileRows();
        }

        SaveSession();
        RefreshActions();
    }

    private async Task LaunchProductAsync(BuildSettings settings)
    {
        var target = ResolveProduct(settings);
        await LaunchAsync(target.Launch, Localize("Cannot launch product", "A termék nem indítható"), target.Path);
        RefreshActions();
    }

    private static BuildSettings SolutionGenerationSettings(BuildSettings settings) =>
        settings with { Operation = BariOperation.GenerateSolution, OpenSolution = false };

    private async Task GenerateAndOpenSolutionAsync(BuildProfile profile)
    {
        // Barbarian chooses the profile's solution after bari exits. Passing --open would let bari launch its own choice.
        var generation = SolutionGenerationSettings(profile.Settings);
        var run = await RunAsync(generation, profile.Name, BariOperation.GenerateSolution);
        if (run is null || (await run.Completion).Outcome != BuildOutcome.Succeeded || shutdown)
            return;

        var solution = ExternalTools.ResolveSolution(run.Context.Plan.WorkingDirectory, run.Context.Settings);
        var title = Localize("Cannot open Visual Studio solution", "A Visual Studio-megoldás nem nyitható meg");
        if (!solution.IsAvailable)
        {
            await ReportLaunchFailureAsync(title, Details(DesktopLabels.LaunchIssueText(ui, solution.Issue), solution.Path));
            return;
        }

        await LaunchAsync(() => integration.OpenSolution(solution), title, solution.Path);
        RefreshActions();
    }

    private async Task LaunchAsync(Action launch, string title, string? file)
    {
        try
        {
            await Task.Run(launch);
        }
        catch (Exception ex)
        {
            await ReportLaunchFailureAsync(title, Details(file, ex.Message));
        }
    }

    private Task ReportLaunchFailureAsync(string title, string message)
    {
        if (shutdown)
            return Task.CompletedTask;
        if (IsVisible)
            return ui.Notice(this, title, message);
        error = DetailsInline(title, message);
        RefreshStatus();
        return Task.CompletedTask;
    }

    private void ToggleLog()
    {
        Settings.LogExpanded = !Settings.LogExpanded;
        RefreshLogExpansion();
        SaveSession();
    }

    private void RefreshLogExpansion()
    {
        if (logPanel is null)
            return;
        var title = Localize("Build log", "Buildnapló");
        var header = DesktopUi.Horizontal(9);
        header.Children.Add(DesktopUi.Icon(Settings.LogExpanded ? "Collapse" : "Right", ui.Foreground, 14));
        header.Children.Add(ui.Text(title, weight: FontWeight.SemiBold));
        toggleLog.Content = header;
        DesktopUi.Describe(toggleLog, title, Settings.LogExpanded ? Localize("Collapse log", "Napló összecsukása") :
            Localize("Expand compact log", "Kompakt napló kibontása"));
        expandLog.IsEnabled = latestRun is not null;
        compactLog.Control.IsVisible = Settings.LogExpanded;
        logPanel.VerticalAlignment = Settings.LogExpanded ? VerticalAlignment.Stretch : VerticalAlignment.Top;
        ApplyProfileViewport();
    }

    private void RunStarted(BuildRun run) => Dispatcher.UIThread.Post(() =>
    {
        run.LaunchWhenFinished = run.Context.BuildsProduct && Settings.LaunchWhenFinished;
        latestRun = run;
        compactLog.UseRun(run);
        expandLog.IsEnabled = true;
        if (IsVisible)
            ShowLog(run);
        RefreshStatus();
        RefreshActions();
    });

    internal void SetLaunchWhenFinished(bool value, BuildRun? source = null)
    {
        var active = runner.ActiveRun;
        if (value == Settings.LaunchWhenFinished || (source is not null && source != active))
            return;

        Settings.LaunchWhenFinished = value;
        if (active is { Outcome: BuildOutcome.Running } && active.Context.BuildsProduct)
        {
            active.LaunchWhenFinished = value;
            if (runWindows.TryGetValue(active.Id, out var log))
                log.RefreshLaunchControls();
        }
        autoLaunchCurrent.IsChecked = value;
        SaveSession();
    }

    internal bool IsCleaning(BuildRun run) => maintenance.ContainsKey(run.Context.Plan.WorkingDirectory);

    internal async Task LaunchRunProductAsync(BuildRun run)
    {
        if (shutdown || !run.Context.BuildsProduct || run.Outcome == BuildOutcome.Running || IsCleaning(run))
            return;
        var target = run.Context.ResolveProduct();
        await LaunchAsync(target.Launch, Localize("Cannot launch product", "A termék nem indítható"), target.Path);
    }

    private void RunFinished(BuildRun run) => Dispatcher.UIThread.Post(async () =>
    {
        RefreshActions();
        RefreshStatus();
        if (run.LaunchWhenFinished && run.Outcome == BuildOutcome.Succeeded && run.Context.ResolveProduct().IsAvailable)
            await LaunchRunProductAsync(run);
    });

    private void ShowLog(BuildRun? run, bool firstError = false)
    {
        if (run is null)
            return;
        if (!runWindows.TryGetValue(run.Id, out var window))
        {
            var newWindow = new RunLogWindow(this, ui, run);
            runWindows.Add(run.Id, newWindow);
            newWindow.Closed += (_, _) => runWindows.Remove(run.Id);
            newWindow.Show();
            window = newWindow;
        }

        if (window.WindowState == WindowState.Minimized)
            window.WindowState = WindowState.Normal;
        window.Activate();
        if (firstError)
            Dispatcher.UIThread.Post(window.ShowFirstError, DispatcherPriority.Background);
    }

    private void RefreshStatus()
    {
        var run = latestRun;
        string glyph;
        IBrush tone;
        if (run is null)
        {
            lastStatus.Text = error ?? Localize("Ready", "Kész");
            glyph = error is null ? "About" : "Error";
            tone = error is null ? ui.Secondary : ui.Error;
        }
        else
        {
            var context = run.Context;
            var exit = run.ExitCode is { } code ? $"{Localize("Exit code", "Kilépési kód")} {code}" : "";
            var warningCount = run.Log.Snapshot(0).WarningCount;
            var warnings = warningCount > 0 ? $"{Localize("Warnings", "Figyelmeztetések")} {warningCount}" : "";
            lastStatus.Text = DetailsInline(BuildLogView.Outcome(ui, run.Outcome), context.ProfileName, DesktopLabels.Operation(ui, context.Settings.Operation),
                $"{run.Elapsed:hh\\:mm\\:ss}", exit, warnings, error);
            glyph = run.Outcome switch
            {
                BuildOutcome.Running => "Running",
                BuildOutcome.Succeeded => "Check",
                BuildOutcome.Failed => "Error",
                _ => "Stop"
            };
            tone = run.Outcome == BuildOutcome.Failed ? ui.Error : ui.Accent;
        }

        if (!Equals(statusIcon.Tag, glyph))
        {
            statusIcon.Tag = glyph;
            statusIcon.Content = DesktopUi.Icon(glyph, tone);
        }
        DesktopUi.Describe(lastStatus, lastStatus.Text ?? "", Details(lastStatus.Text,
            run?.Context.Plan.WorkingDirectory, run is null ? null : ui.CommandPreview(run.Context.Plan)));
        var outcomes = maintenance.Values.Select(path =>
            DetailsInline(Localize("Clearing folder", "Mappa törlése folyamatban"), path)).ToList();
        if (lastCleanup is { } result)
        {
            var outcome = result.Error is null ? Localize("Folder cleared", "A mappa törölve")
                : Localize("Folder cleanup failed", "A mappa törlése sikertelen");
            outcomes.Add(DetailsInline(outcome, result.Path, result.Error));
        }

        cleanupStatus.IsVisible = outcomes.Count > 0;
        cleanupStatus.Text = DetailsInline([.. outcomes]);
        cleanupStatus.Foreground = lastCleanup?.Error is null ? ui.Secondary : ui.Error;
        DesktopUi.Describe(cleanupStatus, Localize("Worktree cleanup", "Munkafa tisztítása"), Details([.. outcomes]));
    }
}
