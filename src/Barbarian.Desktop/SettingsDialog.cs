using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Barbarian.Core;

namespace Barbarian.Desktop;

internal sealed class SettingsDialog
{
    private readonly MainWindow owner;
    private readonly DesktopUi ui;
    private readonly IDesktopIntegration integration;
    private readonly Window dialog;
    private readonly Action persist;
    private bool external;

    private SettingsDialog(MainWindow owner, DesktopUi ui, IDesktopIntegration integration, Action persist, bool external)
    {
        this.owner = owner;
        this.ui = ui;
        this.integration = integration;
        this.persist = persist;
        this.external = external;
        dialog = ui.Dialog(owner, ui.T("Settings", "Beállítások"), 640);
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
        var body = DesktopUi.Vertical(15);
        body.Margin = new Thickness(18);
        var tabs = DesktopUi.Horizontal(7);
        var preferences = ui.Button(ui.T("General", "Általános"), () => SelectTab(false), !external);
        var tools = ui.Button(ui.T("External tools", "Külső eszközök"), () => SelectTab(true), external);
        if (external)
            preferences.IsEnabled = false;
        tabs.Children.Add(preferences);
        tabs.Children.Add(tools);
        if (external)
        {
            tabs.IsVisible = false;
            title = ui.T("External tools", "Külső eszközök");
        }

        body.Children.Add(tabs);
        body.Children.Add(external ? ExternalToolsPage() : PreferencesPage());
        dialog.Content = ui.Shell(dialog, title, new ScrollViewer { Content = body });
    }

    private void SelectTab(bool showTools)
    {
        if (showTools == external)
            return;
        external = showTools;
        Refresh();
    }

    private Control PreferencesPage()
    {
        var page = DesktopUi.Vertical(12);
        var form = ui.Form();
        var state = ui.Settings;
        var theme = ui.Choice(ui.T("Theme", "Téma"), Enum.GetValues<AppTheme>(), state.Theme, value => value switch
        {
            AppTheme.Light => ui.T("Light", "Világos"),
            AppTheme.Dark => ui.T("Dark", "Sötét"),
            _ => ui.T("System", "Rendszer")
        });
        var language = ui.Choice(ui.T("Language", "Nyelv"), Enum.GetValues<AppLanguage>(), state.Language,
            value => value == AppLanguage.Hungarian ? "Magyar" : "English");
        var font = ui.Choice(ui.T("Font size", "Betűméret"), new[] { 12, 14, 16, 18 }, state.FontSize,
            value => value.ToString());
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

        ui.Field(form, ui.T("Theme", "Téma"), theme);
        ui.Field(form, ui.T("Language", "Nyelv"), language);
        ui.Field(form, ui.T("Font size", "Betűméret"), font);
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

        theme.SelectionChanged += (_, _) =>
        {
            state.Theme = DesktopUi.Value(theme, state.Theme);
            ApplyAppearance();
        };
        language.SelectionChanged += (_, _) =>
        {
            state.Language = DesktopUi.Value(language, state.Language);
            ApplyAppearance();
        };
        font.SelectionChanged += (_, _) =>
        {
            state.FontSize = DesktopUi.Value(font, state.FontSize);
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

        var update = DesktopUi.Vertical(7);
        update.Children.Add(ui.Text($"Barbarian {integration.Version}", weight: FontWeight.SemiBold));
        var updateStatus = ui.Muted(integration.UpdateStatus);
        updateStatus.TextWrapping = TextWrapping.Wrap;
        update.Children.Add(updateStatus);
        var buttons = new WrapPanel { ItemSpacing = 8, LineSpacing = 5 };
        var check = ui.Button(ui.T("Check for updates", "Frissítések keresése"));
        var restart = ui.Button(ui.T("Restart to update", "Újraindítás a frissítéshez"), integration.RestartToUpdate, true);
        buttons.Children.Add(check);
        buttons.Children.Add(restart);
        buttons.Children.Add(AboutDialog.RepositoryLink(ui));
        var aboutLabel = ui.T("About", "Névjegy");
        var about = new HyperlinkButton { Content = aboutLabel, Padding = new Thickness(7, 4), VerticalAlignment = VerticalAlignment.Center };
        DesktopUi.Describe(about, aboutLabel, ui.T("Version and license", "Verzió és licenc"));
        about.Click += async (_, _) => await AboutDialog.ShowAsync(dialog, ui, integration.Version);
        buttons.Children.Add(about);
        update.Children.Add(buttons);
        page.Children.Add(new Border
        {
            Child = update,
            Background = ui.Surface,
            BorderBrush = ui.Border,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(5),
            Padding = new Thickness(11)
        });

        void RefreshUpdate()
        {
            updateStatus.Text = integration.UpdateStatus;
            restart.IsVisible = integration.CanRestartToUpdate;
            DesktopUi.Describe(updateStatus, updateStatus.Text ?? "");
        }

        EventHandler<VisualTreeAttachmentEventArgs> detach = (_, _) =>
            integration.UpdateStateChanged -= UpdateChanged;
        update.DetachedFromVisualTree += detach;
        void UpdateChanged() => Dispatcher.UIThread.Post(RefreshUpdate);
        integration.UpdateStateChanged += UpdateChanged;
        RefreshUpdate();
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

        var close = ui.Button(ui.T("Close", "Bezárás"), dialog.Close);
        close.IsCancel = true;
        page.Children.Add(ui.Footer(close));
        return page;
    }

    private Control ExternalToolsPage()
    {
        var page = DesktopUi.Vertical(12);
        var form = ui.Form();
        var state = ui.Settings;
        var favorites = state.GitClient;
        var bari = DesktopUi.Entry(ui.T("bari executable", "A bari futtatható fájlja"), state.BariPath);
        bari.Watermark = ui.T("Detect on PATH or in C:\\Bari", "Keresés a PATH-ban vagy a C:\\Bari mappában");
        var binRepos = DesktopUi.Entry(ui.T("Binary repository", "Bináris fájlok tárolója"), state.BinaryRepositoryPath);
        binRepos.Watermark = ui.T("Use BINREPOS when empty", "Üres mező esetén a BINREPOS értéke");
        var kind = ui.Choice(ui.T("Git client", "Git-kliens"), Enum.GetValues<GitClientKind>(), favorites.Kind,
            value => value == GitClientKind.SourceGit ? "SourceGit" : ui.T("Custom", "Egyéni"));
        var executable = DesktopUi.Entry(ui.T("Git executable", "A Git-kliens futtatható fájlja"), favorites.Executable);
        var arguments = DesktopUi.Entry(ui.T("Git arguments", "A Git-kliens argumentumai"), string.Join("\n", favorites.Arguments));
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

        var cancel = ui.Button(ui.T("Cancel", "Mégse"), () => SelectTab(false));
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
            SelectTab(false);
        }, true);
        save.IsDefault = true;
        page.Children.Add(ui.Footer(cancel, save));
        return page;
    }
}
