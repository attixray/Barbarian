using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Barbarian.Core;

namespace Barbarian.Desktop;

internal sealed record ProfileEditResult(BuildSettings Settings, BuildProfile? Profile);

internal static class ProfileDialog
{
    internal static Task<ProfileEditResult?> ShowAsync(Window owner, DesktopUi ui, SuiteCatalog? catalog,
        string? worktree, BuildSettings initial, BuildProfile? profile)
    {
        var title = profile is null ? ui.T("New profile", "Új profil") : ui.T("Edit profile", "Profil szerkesztése");
        var dialog = ui.Dialog(owner, title, 720, true);
        var screen = owner.Screens.ScreenFromWindow(owner) ?? owner.Screens.Primary;
        var available = screen?.WorkingArea.Size.ToSize(screen.Scaling) ?? new Size(720, 700);
        dialog.SizeToContent = SizeToContent.Manual;
        dialog.MaxHeight = double.PositiveInfinity;
        dialog.MinWidth = Math.Min(380, available.Width);
        dialog.MinHeight = Math.Min(260, available.Height);
        dialog.Width = Math.Min(720, available.Width);
        dialog.Height = Math.Min(558 + (ui.Settings.FontSize - 12) * 9, available.Height);
        var body = DesktopUi.Vertical(8);
        body.Margin = new Thickness(16, 11);
        var nameLabel = ui.T("Profile name", "Profilnév");
        var profileName = DesktopUi.Entry(nameLabel, profile?.Name);
        profileName.TemplateApplied += (_, e) =>
        {
            if (e.NameScope.Find("PART_Watermark") is TextBlock suggestion)
            {
                suggestion.Foreground = ui.ProfileNameHint;
                suggestion.Opacity = 1;
            }
        };
        if (profile is null)
        {
            dialog.Opened += (_, _) => profileName.Focus();
        }
        profileName.AddHandler(InputElement.KeyDownEvent, (_, e) =>
        {
            if (e.Key == Key.Tab && e.KeyModifiers == KeyModifiers.None &&
                string.IsNullOrEmpty(profileName.Text) && profileName.Watermark is { Length: > 0 } suggestion)
            {
                profileName.Text = suggestion;
                // Leave Tab unhandled so normal forward focus navigation still runs.
            }
        }, RoutingStrategies.Tunnel);
        var productLabel = ui.T("Product", "Termék");
        var goalLabel = ui.T("Goal", "Buildcél");
        var logLabel = ui.T("Logging", "Naplózás");
        var products = catalog?.Products.Select(product => product.Name) ?? [];
        var product = ui.Choice(productLabel, SortedChoices(products, initial.Product), initial.Product, value => value);
        var initialGoal = string.IsNullOrWhiteSpace(initial.Goal)
            ? BuildAvailability.SuggestGoal(catalog, initial.Product, null)
            : initial.Goal;
        var goal = ui.Choice(goalLabel, SortedChoices(catalog?.Goals ?? [], initialGoal), initialGoal, value => value);
        var logging = ui.Choice(logLabel, Enum.GetValues<BariLogging>(), initial.Logging,
            value => DesktopLabels.Logging(ui, value));
        var soft = DesktopUi.Check(ui.T("Soft clean", "Kímélő tisztítás"), initial.SoftClean);
        var keep = DesktopUi.Check(ui.T("Keep references", "Hivatkozások megtartása"), initial.KeepReferences);
        var openLabel = ui.T("Open after generating a solution", "Megnyitás a megoldás létrehozása után");
        var open = DesktopUi.Check(openLabel, initial.OpenSolution);
        DesktopUi.Describe(open, openLabel, ui.T(
            "Applies to … → Generate VS solution. The Visual Studio button always regenerates and opens the selected solution.",
            "A … → VS-megoldás létrehozása műveletre vonatkozik. A Visual Studio gomb mindig újragenerálja, majd megnyitja a kiválasztott megoldást."));
        var runTests = DesktopUi.Check(ui.T("Run tests after build", "Tesztek futtatása a build után"), initial.RunTestsAfterBuild);
        var solutionLabel = ui.T("Solution to open", "Megnyitandó megoldás");
        var solutionVariant = ui.Choice(solutionLabel, Enum.GetValues<BariSolutionVariant>(), initial.SolutionVariant, value => value switch
        {
            BariSolutionVariant.WithTests => ui.T("With tests", "Tesztekkel"),
            BariSolutionVariant.WithoutTests => ui.T("Without tests", "Tesztek nélkül"),
            _ => ui.T("Automatic (prefer with tests)", "Automatikus (elsősorban tesztekkel)")
        });
        DesktopUi.Describe(solutionVariant, solutionLabel, ui.T("Used by Open in Visual Studio. A solution override takes precedence.",
            "A Megnyitás a Visual Studióban művelethez. A megadott megoldásfájl elsőbbséget élvez."));
        var runMode = ui.Settings.RunMode;
        var cleaning = runMode is BariOperation.Rebuild or BariOperation.Pack;
        soft.IsVisible = keep.IsVisible = cleaning;
        var options = new WrapPanel { ItemSpacing = 16, Children = { soft, keep, runTests } };
        var startup = DesktopUi.Entry(ui.T("Executable override", "Futtatható fájl felülbírálása"), initial.StartupOverride);
        startup.Watermark = ui.T("Relative to target/<product>", "A target/<termék> mappához képest relatív");
        var startupChoices = new ContentControl { HorizontalContentAlignment = HorizontalAlignment.Stretch };
        var solution = DesktopUi.Entry(ui.T("Solution override", "Megoldásfájl felülbírálása"), initial.SolutionOverride);
        solution.Watermark = ui.T("Relative to target", "A target mappához képest relatív");
        var browseStartup = ui.Button(ui.T("Browse", "Tallózás"));
        var browseSolution = ui.Button(ui.T("Browse", "Tallózás"));
        browseStartup.IsEnabled = worktree is not null;
        browseSolution.IsEnabled = worktree is not null;
        var commandLabel = $"{ui.CommandLabel} · {DesktopLabels.Operation(ui, runMode)}";
        var preview = DesktopUi.Entry(commandLabel, readOnly: true);
        var availability = ui.Muted("");
        availability.Foreground = ui.Warning;
        availability.TextWrapping = TextWrapping.Wrap;

        string? OutputPath() => worktree is null ? null : Path.Combine(worktree, "target");
        browseStartup.Click += async (_, _) =>
        {
            if (OutputPath() is not { } target || DesktopUi.Value(product, "") is not { Length: > 0 } selected)
                return;
            var folder = Path.Combine(target, selected);
            await SelectRelative(dialog, ui, startup, folder, "*.exe", ui.T("Choose a product executable", "Válasszon futtatható fájlt"));
        };
        browseSolution.Click += async (_, _) =>
        {
            if (OutputPath() is { } folder)
                await SelectRelative(dialog, ui, solution, folder, "*.sln", ui.T("Choose a generated solution", "Válasszon létrehozott megoldást"));
        };

        body.Children.Add(Labeled(nameLabel, profileName));
        var buildFields = FieldGrid(3, Labeled(productLabel, product), Labeled(goalLabel, goal), Labeled(logLabel, logging));
        body.Children.Add(buildFields);
        body.Children.Add(options);
        var solutionOptions = DesktopUi.Vertical(3);
        solutionOptions.Children.Add(Labeled(solutionLabel, solutionVariant));
        solutionOptions.Children.Add(open);
        var outputFields = FieldGrid(2, Labeled(ui.T("Startup project", "Indítóprojekt"), startupChoices), solutionOptions);
        body.Children.Add(outputFields);
        var paths = ui.Form();
        ui.Field(paths, ui.T("Executable path", "Program útvonala"), startup, browseStartup);
        ui.Field(paths, ui.T("Solution path", "Megoldás útvonala"), solution, browseSolution);
        body.Children.Add(paths);
        body.SizeChanged += (_, e) =>
        {
            buildFields.Columns = e.NewSize.Width < 550 ? 1 : 3;
            outputFields.Columns = e.NewSize.Width < 490 ? 1 : 2;
        };
        var commands = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), ColumnSpacing = 8 };
        commands.Children.Add(preview);
        var copyCommand = ui.CopyCommandButton(dialog, () => CommandPlan(Read()));
        DesktopUi.Add(commands, copyCommand, 0, 1);
        body.Children.Add(Labeled(commandLabel, commands));
        body.Children.Add(availability);

        var use = ui.Button(ui.T("Use settings", "Beállítások használata"),
            () => dialog.Close(new ProfileEditResult(Read().AsProfile(), null)));
        var save = ui.Button(ui.T("Save", "Mentés"), () => Save(profile?.Id ?? Guid.NewGuid()), true);
        save.IsDefault = true;
        var saveAs = ui.Button(ui.T("Save as", "Mentés másként"), () => Save(Guid.NewGuid()));
        var cancel = ui.Button(ui.T("Cancel", "Mégse"), dialog.Close);
        cancel.IsCancel = true;
        saveAs.IsVisible = profile is not null;
        var footer = new WrapPanel
        {
            HorizontalAlignment = HorizontalAlignment.Right,
            ItemSpacing = 6, LineSpacing = 4,
            Children = { cancel, use, saveAs, save }
        };
        var layout = new Grid { RowDefinitions = new RowDefinitions("*,Auto") };
        layout.Children.Add(new ScrollViewer
        {
            Content = body, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto
        });
        DesktopUi.Add(layout, new Border
        {
            Child = footer, Padding = new Thickness(12, 8), Background = ui.Surface,
            BorderBrush = ui.Border, BorderThickness = new Thickness(0, 1, 0, 0)
        }, 1);
        dialog.Content = ui.Shell(dialog, title, layout, resizable: true);

        product.SelectionChanged += (_, _) =>
        {
            var value = DesktopUi.Value(product, "");
            var suggested = BuildAvailability.SuggestGoal(catalog, value, DesktopUi.Value(goal, ""));
            var option = goal.Items.OfType<ComboBoxItem>().FirstOrDefault(item =>
                string.Equals(item.Tag as string, suggested, StringComparison.Ordinal));
            if (option is not null)
                goal.SelectedItem = option;
            UpdateStartupChoices();
            Refresh();
        };
        goal.SelectionChanged += (_, _) => Refresh();
        logging.SelectionChanged += (_, _) => Refresh();
        soft.IsCheckedChanged += (_, _) => Refresh();
        keep.IsCheckedChanged += (_, _) => Refresh();
        runTests.IsCheckedChanged += (_, _) => Refresh();
        solutionVariant.SelectionChanged += (_, _) => Refresh();
        startup.TextChanged += (_, _) => Refresh();
        solution.TextChanged += (_, _) => Refresh();
        profileName.TextChanged += (_, _) => Refresh();
        UpdateStartupChoices();
        Refresh();
        return dialog.ShowDialog<ProfileEditResult?>(owner);

        StackPanel Labeled(string label, Control field)
        {
            var panel = DesktopUi.Vertical(3);
            panel.Children.Add(ui.Muted(label));
            panel.Children.Add(field);
            return panel;
        }

        static UniformGrid FieldGrid(int columns, params Control[] fields)
        {
            var grid = new UniformGrid { Columns = columns, ColumnSpacing = 12, RowSpacing = 7 };
            foreach (var field in fields)
                grid.Children.Add(field);
            return grid;
        }

        void UpdateStartupChoices()
        {
            var declared = catalog?.Products.FirstOrDefault(entry => entry.Name == DesktopUi.Value(product, ""))?.Startups ?? [];
            var automatic = ui.T("Automatic", "Automatikus");
            var choices = ui.Choice(ui.T("Startup project", "Indítóprojekt"),
                new[] { "" }.Concat(declared.Select(ExternalTools.StartupExecutableName)),
                startup.Text ?? "", value => value.Length == 0 ? automatic : value);
            if (choices.SelectedIndex < 0)
                choices.SelectedIndex = 0;
            choices.IsEnabled = declared.Count > 0;
            choices.SelectionChanged += (_, _) => startup.Text = DesktopUi.Value(choices, "");
            startupChoices.Content = choices;
        }

        BuildSettings Read() => initial with
        {
            Product = DesktopUi.Value(product, ""),
            Goal = DesktopUi.Value(goal, ""),
            Logging = DesktopUi.Value(logging, BariLogging.Normal),
            SoftClean = soft.IsChecked == true,
            KeepReferences = keep.IsChecked == true,
            OpenSolution = open.IsChecked == true,
            RunTestsAfterBuild = runTests.IsChecked == true,
            SolutionVariant = DesktopUi.Value(solutionVariant, BariSolutionVariant.Automatic),
            StartupOverride = string.IsNullOrWhiteSpace(startup.Text) ? null : startup.Text.Trim(),
            SolutionOverride = string.IsNullOrWhiteSpace(solution.Text) ? null : solution.Text.Trim()
        };

        BariBuildPlan CommandPlan(BuildSettings draft) => BariInvocation.CreatePlan(ui.Settings.BariPath, worktree ?? "",
            draft.ForRunMode(runMode) with
            {
                Goal = string.IsNullOrWhiteSpace(draft.Goal) ? catalog?.DefaultGoal ?? "" : draft.Goal
            });

        void Refresh()
        {
            var draft = Read();
            solutionVariant.IsEnabled = draft.SolutionOverride is null;
            var suggestion = string.IsNullOrEmpty(profileName.Text) ? SuggestedName(ui, draft) : null;
            profileName.Watermark = suggestion;
            var hint = suggestion is null ? nameLabel : ui.T(
                $"Suggested name: {suggestion}\nPress Tab to accept.",
                $"Javasolt név: {suggestion}\nElfogadás a Tab billentyűvel.");
            DesktopUi.Describe(profileName, nameLabel, hint);
            save.IsEnabled = !string.IsNullOrWhiteSpace(profileName.Text);
            saveAs.IsEnabled = save.IsEnabled;
            preview.Text = ui.CommandPreview(CommandPlan(draft));
            ui.DescribeCommandCopy(copyCommand, worktree);
            DesktopUi.Describe(preview, commandLabel,
                $"{worktree}\n{preview.Text}");
            var issue = DesktopLabels.BuildIssueText(ui,
                BuildAvailability.Check(catalog, worktree, ui.Settings.BariPath, draft.ForRunMode(runMode)));
            if (cleaning)
                issue = string.Join(Environment.NewLine, new[] { issue, ui.T("Cleanup affects all products in this checkout.",
                    "A tisztítás a munkafa összes termékét érinti.") }.Where(value => value.Length != 0));
            availability.Text = issue;
            availability.IsVisible = issue.Length != 0;
        }

        void Save(Guid id)
        {
            if (profileName.Text?.Trim() is { Length: > 0 } name)
            {
                var settings = Read().AsProfile();
                dialog.Close(new ProfileEditResult(settings, new BuildProfile(id, name, settings)));
            }
        }
    }

    private static string? SuggestedName(DesktopUi ui, BuildSettings draft)
    {
        var parts = new List<string>();
        if (!string.IsNullOrWhiteSpace(draft.Product))
            parts.Add(draft.Product);
        if (!string.IsNullOrWhiteSpace(draft.Goal))
            parts.Add(draft.Goal);

        if (draft.RunTestsAfterBuild)
            parts.Add(ui.T("run tests", "tesztfuttatás"));
        if (draft.SoftClean)
            parts.Add(ui.T("soft clean", "kímélő tisztítás"));
        if (draft.KeepReferences)
            parts.Add(ui.T("keep references", "hivatkozások megtartása"));
        if (draft.Logging != BariLogging.Normal)
            parts.Add(DesktopLabels.Logging(ui, draft.Logging));
        if (draft.SolutionOverride is null && draft.SolutionVariant == BariSolutionVariant.WithTests)
            parts.Add(ui.T("solution with tests", "tesztes megoldás"));
        else if (draft.SolutionOverride is null && draft.SolutionVariant == BariSolutionVariant.WithoutTests)
            parts.Add(ui.T("solution without tests", "megoldás tesztek nélkül"));

        return parts.Count == 0 ? null : string.Join(" · ", parts);
    }

    private static IEnumerable<string> SortedChoices(IEnumerable<string> items, string selected)
        => new[] { selected }.Concat(items).Where(value => !string.IsNullOrWhiteSpace(value))
            .Distinct(StringComparer.Ordinal)
            .Order(StringComparer.OrdinalIgnoreCase)
            .ThenBy(value => value, StringComparer.Ordinal);

    private static async Task SelectRelative(Window owner, DesktopUi ui, TextBox field, string folder,
        string pattern, string title)
    {
        var chosen = await ui.PickFile(owner, title, pattern, folder);
        if (chosen is null)
            return;
        var relative = Path.GetRelativePath(folder, chosen);
        if (relative == ".." || relative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal)
            || Path.IsPathRooted(relative))
        {
            await ui.Notice(owner, title, DesktopLabels.LaunchIssueText(ui, LaunchIssue.InvalidPath) + Environment.NewLine + folder);
            return;
        }

        field.Text = relative;
    }
}
