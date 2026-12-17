using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Barbarian.Core;

namespace Barbarian.Desktop;

internal sealed partial class SettingsDialog
{
    private sealed record ToolsDraft(string? BariPath, string? BinaryRepository, GitClientKind Kind,
        string? Executable, string? Arguments);

    private readonly MainWindow owner;
    private readonly DesktopUi ui;
    private readonly IDesktopIntegration integration;
    private readonly Window dialog;
    private readonly Action persist;
    private int selectedPage;
    private Func<ToolsDraft>? readToolsDraft;

    private SettingsDialog(MainWindow owner, DesktopUi ui, IDesktopIntegration integration, Action persist, bool external)
    {
        this.owner = owner;
        this.ui = ui;
        this.integration = integration;
        this.persist = persist;
        selectedPage = external ? 1 : 0;
        dialog = ui.Dialog(owner, ui.T("Settings", "Beállítások"), 790);
        dialog.SizeToContent = SizeToContent.Manual;
        dialog.Height = Math.Min(610, dialog.MaxHeight);
        Refresh();
    }

    internal static Task ShowAsync(MainWindow owner, DesktopUi ui, IDesktopIntegration integration, Action persist, bool external)
    {
        var settings = new SettingsDialog(owner, ui, integration, persist, external);
        return settings.dialog.ShowDialog(owner);
    }

    private void Refresh()
    {
        var title = ui.T("Settings", "Beállítások");
        var pages = new (string Label, Control Content)[]
        {
            (ui.T("General", "Általános"), PreferencesPage()),
            (ui.T("External tools", "Külső eszközök"), ExternalToolsPage(readToolsDraft?.Invoke())),
            (ui.T("Appearance", "Megjelenés"), AppearancePage()),
            (ui.T("Updates", "Frissítések"), UpdatesPage()),
            (ui.T("About", "Névjegy"), Backdrop.WrapAbout(ui, CloseablePage(AboutPage.Create(dialog, ui, integration.Version))))
        };
        var navigation = new ListBox
        {
            MinWidth = 142,
            Padding = new Thickness(8, 12),
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            ItemsSource = pages.Select(item => item.Label).ToArray(),
            SelectedIndex = selectedPage
        };
        DesktopUi.Describe(navigation, ui.T("Settings pages", "Beállítási lapok"));
        var sidebar = new Border
        {
            Background = ui.Surface,
            BorderBrush = ui.Border,
            BorderThickness = new Thickness(0, 0, 1, 0),
            Child = navigation
        };
        var page = new ContentControl
        {
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            VerticalContentAlignment = VerticalAlignment.Stretch,
            Content = pages[navigation.SelectedIndex].Content
        };
        navigation.SelectionChanged += (_, _) =>
        {
            var index = navigation.SelectedIndex;
            if (index < 0)
                return;
            selectedPage = index;
            page.Content = pages[index].Content;
        };
        var body = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*"), Children = { sidebar } };
        DesktopUi.Add(body, page, 0, 1);
        dialog.Content = ui.Shell(dialog, title, body);
    }

    private void ReturnToGeneral()
    {
        readToolsDraft = null;
        selectedPage = 0;
        Refresh();
    }

    private Control Page(Control content, params Button[] actions)
    {
        var scroll = new ScrollViewer
        {
            Padding = new Thickness(18, 14),
            Content = content
        };
        var footer = ui.Footer(actions);
        footer.Margin = new Thickness(18, 10, 18, 12);
        var layout = new Grid { RowDefinitions = new RowDefinitions("*,Auto"), Children = { scroll } };
        DesktopUi.Add(layout, footer, 1);
        return layout;
    }

    private Control CloseablePage(Control content)
    {
        var close = ui.Button(ui.T("Close", "Bezárás"), dialog.Close);
        close.IsCancel = true;
        return Page(content, close);
    }

    private Control PreferencesPage()
    {
        var page = DesktopUi.Vertical(12);
        var form = ui.Form();
        var state = ui.Settings;
        var language = ui.Choice(ui.T("Language", "Nyelv"), Enum.GetValues<AppLanguage>(), state.Language,
            value => value == AppLanguage.Hungarian ? "Magyar" : "English");
        var shellLabel = ui.T("Command format", "Parancsformátum");
        var shell = ui.Choice(shellLabel, Enum.GetValues<CommandShell>(), state.CommandShell,
            value => value == CommandShell.PowerShell ? "PowerShell" : ui.T("Command Prompt (CMD)", "Parancssor (CMD)"));
        DesktopUi.Describe(shell, shellLabel, ui.T("Used by all command previews and copy buttons.",
            "A parancselőnézetek és a parancsmásoló gombok ezt a formátumot használják."));
        var signIn = DesktopUi.Check(ui.T("Start at Windows sign-in", "Indítás a Windowsba való bejelentkezéskor"), state.StartAtSignIn);
        var closeToTray = DesktopUi.Check(ui.T("Close to notification area", "Bezárás az értesítési területre"), state.CloseToTray);
        var notifications = ui.Choice(ui.T("Build notifications", "Buildértesítések"), Enum.GetValues<NotificationMode>(), state.Notifications,
            value => value switch
            {
                NotificationMode.AllCompletions => ui.T("All completions", "Minden befejezés"),
                NotificationMode.FailuresOnly => ui.T("Failures only", "Csak a sikertelenek"),
                _ => ui.T("Off", "Kikapcsolva")
            });

        ui.Field(form, ui.T("Language", "Nyelv"), language);
        ui.Field(form, shellLabel, shell);
        ui.Field(form, ui.T("Build notifications", "Buildértesítések"), notifications);
        ui.Field(form, "", signIn);
        ui.Field(form, "", closeToTray);
        var importLabel = ui.T("Import CsaBari profiles…", "CsaBari-profilok importálása…");
        var import = ui.Button(importLabel);
        DesktopUi.Describe(import, importLabel, ui.T("Preview saved presets from CsaBari settings.xml.",
            "A CsaBari settings.xml fájljában mentett profilok előnézete."));
        import.Click += async (_, _) => await CsaBariImportDialog.ShowAsync(dialog, owner, ui);
        ui.Field(form, ui.T("Saved profiles", "Mentett profilok"), import);
        page.Children.Add(form);

        void ApplyAppearance()
        {
            owner.RefreshPreferences();
            Refresh();
        }

        language.SelectionChanged += (_, _) =>
        {
            state.Language = DesktopUi.Value(language, state.Language);
            ApplyAppearance();
        };
        shell.SelectionChanged += (_, _) =>
        {
            state.CommandShell = DesktopUi.Value(shell, CommandShell.Cmd);
            ApplyAppearance();
        };
        signIn.IsCheckedChanged += async (_, _) =>
        {
            var enabled = signIn.IsChecked == true;
            if (enabled == state.StartAtSignIn)
                return;
            try
            {
                integration.ApplyStartupPreference(enabled);
                state.StartAtSignIn = enabled;
                persist();
            }
            catch (Exception ex)
            {
                signIn.IsChecked = state.StartAtSignIn;
                await ui.Notice(dialog, ui.T("Startup setting unavailable", "Az indítási beállítás nem érhető el"), ex.Message);
            }
        };
        closeToTray.IsCheckedChanged += (_, _) =>
        {
            state.CloseToTray = closeToTray.IsChecked == true;
            persist();
        };
        notifications.SelectionChanged += (_, _) =>
        {
            state.Notifications = DesktopUi.Value(notifications, state.Notifications);
            persist();
        };

        return CloseablePage(page);
    }

    private Control UpdatesPage()
    {
        var update = DesktopUi.Vertical(10);
        update.Children.Add(ui.Heading(ui.T("Updates", "Frissítések")));
        update.Children.Add(ui.Text(ui.T($"Current version {integration.Version}", $"Jelenlegi verzió {integration.Version}")));
        var updateStatus = ui.Muted(integration.UpdateStatus);
        updateStatus.TextWrapping = TextWrapping.Wrap;
        update.Children.Add(updateStatus);
        var buttons = new WrapPanel { ItemSpacing = 8, LineSpacing = 5 };
        var check = ui.Button(ui.T("Check for updates", "Frissítések keresése"));
        var restart = ui.Button(ui.T("Restart to update", "Újraindítás a frissítéshez"), integration.RestartToUpdate, true);
        buttons.Children.Add(check);
        buttons.Children.Add(restart);
        var releasesLabel = ui.T("Release notes", "Kiadási megjegyzések");
        var releases = new HyperlinkButton
        {
            Content = releasesLabel, NavigateUri = new Uri(WindowsServices.RepositoryUrl + "/releases"),
            Padding = new Thickness(7, 4), VerticalAlignment = VerticalAlignment.Center
        };
        DesktopUi.Describe(releases, releasesLabel);
        buttons.Children.Add(releases);
        update.Children.Add(buttons);

        void RefreshUpdate()
        {
            updateStatus.Text = integration.UpdateStatus;
            restart.IsVisible = integration.CanRestartToUpdate;
            DesktopUi.Describe(updateStatus, updateStatus.Text ?? "");
        }

        void UpdateChanged() => Dispatcher.UIThread.Post(RefreshUpdate);
        update.AttachedToVisualTree += (_, _) =>
        {
            integration.UpdateStateChanged += UpdateChanged;
            RefreshUpdate();
        };
        update.DetachedFromVisualTree += (_, _) => integration.UpdateStateChanged -= UpdateChanged;
        check.Click += async (_, _) =>
        {
            check.IsEnabled = false;
            try
            {
                await integration.CheckForUpdatesAsync();
            }
            catch (Exception ex)
            {
                await ui.Notice(dialog, ui.T("Update check failed", "A frissítés ellenőrzése sikertelen"), ex.Message);
            }
            finally
            {
                RefreshUpdate();
                check.IsEnabled = true;
            }
        };

        return CloseablePage(update);
    }

    private Control ExternalToolsPage(ToolsDraft? draft)
    {
        var page = DesktopUi.Vertical(12);
        var form = ui.Form();
        var state = ui.Settings;
        var favorites = state.GitClient;
        draft ??= new ToolsDraft(state.BariPath, state.BinaryRepositoryPath, favorites.Kind, favorites.Executable,
            string.Join("\n", favorites.Arguments));
        var bari = DesktopUi.Entry(ui.T("bari executable", "A bari futtatható fájlja"), draft.BariPath);
        bari.Watermark = ui.T("Detect on PATH or in C:\\Bari", "Keresés a PATH-ban vagy a C:\\Bari mappában");
        var binRepos = DesktopUi.Entry(ui.T("Binary repository", "Bináris fájlok tárolója"), draft.BinaryRepository);
        binRepos.Watermark = ui.T("Use BINREPOS when empty", "Üres mező esetén a BINREPOS értéke");
        var kind = ui.Choice(ui.T("Git client", "Git-kliens"), Enum.GetValues<GitClientKind>(), draft.Kind,
            value => value == GitClientKind.SourceGit ? "SourceGit" : ui.T("Custom", "Egyéni"));
        var executable = DesktopUi.Entry(ui.T("Git executable", "A Git-kliens futtatható fájlja"), draft.Executable);
        var arguments = DesktopUi.Entry(ui.T("Git arguments", "A Git-kliens argumentumai"), draft.Arguments);
        readToolsDraft = () => new ToolsDraft(bari.Text, binRepos.Text, DesktopUi.Value(kind, draft.Kind),
            executable.Text, arguments.Text);
        arguments.AcceptsReturn = true;
        arguments.MinHeight = 75;
        arguments.MaxHeight = 130;
        arguments.FontFamily = new FontFamily("Cascadia Mono, Consolas, monospace");
        arguments.TextWrapping = TextWrapping.NoWrap;
        var hint = ui.Muted(ui.T("Enter one argument on each line. {worktree} inserts the selected directory.",
            "Soronként egy argumentumot adjon meg. A {worktree} helyére a kiválasztott mappa kerül."));
        hint.TextWrapping = TextWrapping.Wrap;

        void UpdatePreset()
        {
            var sourceGit = DesktopUi.Value(kind, favorites.Kind) == GitClientKind.SourceGit;
            executable.Watermark = sourceGit
                ? @"%LOCALAPPDATA%\SourceGit\SourceGit.exe"
                : ui.T("Path to your Git client", "A Git-kliens elérési útja");
        }

        kind.SelectionChanged += (_, _) => UpdatePreset();
        UpdatePreset();

        var pickBari = ui.Button(ui.T("Browse", "Tallózás"));
        pickBari.Click += async (_, _) =>
        {
            var path = await ui.PickFile(dialog, ui.T("Locate bari.exe", "A bari.exe megkeresése"), "*.exe");
            if (path is not null)
                bari.Text = path;
        };
        var pickBin = ui.Button(ui.T("Browse", "Tallózás"));
        pickBin.Click += async (_, _) =>
        {
            var path = await ui.PickFolder(dialog, ui.T("Choose a binary repository", "Válasszon binárisfájl-tárolót"));
            if (path is not null)
                binRepos.Text = path;
        };
        var pickGit = ui.Button(ui.T("Browse", "Tallózás"));
        pickGit.Click += async (_, _) =>
        {
            var path = await ui.PickFile(dialog, ui.T("Locate the Git client", "A Git-kliens megkeresése"), "*.exe");
            if (path is not null)
                executable.Text = path;
        };

        ui.Field(form, ui.T("bari executable", "A bari futtatható fájlja"), bari, pickBari);
        ui.Field(form, ui.T("Binary repository", "Bináris fájlok tárolója"), binRepos, pickBin);
        ui.Field(form, ui.T("Git client", "Git-kliens"), kind);
        ui.Field(form, ui.T("Git executable", "A Git-kliens futtatható fájlja"), executable, pickGit);
        ui.Field(form, ui.T("Git arguments", "A Git-kliens argumentumai"), arguments);
        ui.Field(form, "", hint);
        page.Children.Add(form);

        var cancel = ui.Button(ui.T("Cancel", "Mégse"), ReturnToGeneral);
        cancel.IsCancel = true;
        var save = ui.Button(ui.T("Save", "Mentés"), () =>
        {
            state.BariPath = bari.Text?.Trim() ?? "";
            state.BinaryRepositoryPath = string.IsNullOrWhiteSpace(binRepos.Text) ? null : binRepos.Text.Trim();
            state.GitClient = new GitClientSettings
            {
                Kind = DesktopUi.Value(kind, GitClientKind.SourceGit),
                Executable = string.IsNullOrWhiteSpace(executable.Text) ? null : executable.Text.Trim(),
                Arguments = string.IsNullOrEmpty(arguments.Text) ? [] : arguments.Text.Replace("\r\n", "\n").Split('\n')
            };
            owner.RefreshPreferences();
            ReturnToGeneral();
        }, true);
        save.IsDefault = true;
        return Page(page, cancel, save);
    }
}
