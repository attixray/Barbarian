using Avalonia.Controls;
using Avalonia.Threading;
using Barbarian.Core;

namespace Barbarian.Desktop;

public sealed partial class MainWindow
{
    private sealed record RepoItem(string? Path);
    private sealed record CleanupResult(string Path, string? Error);

    private readonly GitWorktreeService git = new();
    private readonly Dictionary<string, string> maintenance = new(StringComparer.OrdinalIgnoreCase);
    private string? repository;
    private GitWorktree? worktree;
    private IReadOnlyList<GitWorktree> worktrees = [];
    private SuiteCatalog? catalog;
    private CheckoutWatcher? watcher;
    private CancellationTokenSource? repositoryChange;
    private CheckoutChange pendingChanges;
    private int catalogGeneration;
    private CleanupResult? lastCleanup;
    private DateTime nextFallbackRefresh;

    private void RefreshSelectors()
    {
        var history = Settings.Repositories.Select(item => item.Root).Concat(repository is null ? [] : [repository])
            .Distinct(StringComparer.OrdinalIgnoreCase).Select(path => new RepoItem(path)).Append(new RepoItem(null));
        var repositorySelector = ui.Choice(Localize("Repository", "Tároló"), history, new RepoItem(repository),
            item => item.Path ?? Localize("Browse for a checkout…", "Munkafa tallózása…"));
        if (repository is null)
            repositorySelector.SelectedIndex = -1;
        repositorySelector.PlaceholderText = Localize("Select a repository", "Válasszon tárolót");
        DesktopUi.Describe(repositorySelector, Localize("Repository", "Tároló"), repository);
        repositorySelector.SelectionChanged += async (_, _) =>
        {
            if (updatingTheme)
                return;
            var item = DesktopUi.Value(repositorySelector, new RepoItem(null));
            if (item.Path is null)
            {
                RefreshSelectors();
                await BrowseRepositoryAsync();
            }
            else if (!SamePath(item.Path, repository))
            {
                await SelectRepositoryAsync(item.Path, preferOpened: false);
            }
        };
        repos.Content = repositorySelector;

        var worktreeSelector = ui.Choice(Localize("Worktree", "Munkafa"), worktrees, worktree!,
            tree => DesktopLabels.Worktree(ui, tree), WorktreeInfo);
        worktreeSelector.PlaceholderText = Localize("Select a worktree", "Válasszon munkafát");
        DesktopUi.Describe(worktreeSelector, Localize("Worktree", "Munkafa"), worktree is null ? null : WorktreeInfo(worktree));
        worktreeSelector.SelectionChanged += async (_, _) =>
        {
            if (!updatingTheme && DesktopUi.Value<GitWorktree?>(worktreeSelector, null) is { } selected && !SamePath(selected.Path, worktree?.Path))
                await UseWorktreeAsync(selected, remember: true);
        };
        worktreeChoices.Content = worktreeSelector;
    }

    private static string WorktreeInfo(GitWorktree tree) => Details(tree.Path, tree.Branch, tree.Commit, tree.Error);

    private async Task BrowseRepositoryAsync()
    {
        var selected = await ui.PickFolder(this, Localize("Choose a Suite checkout", "Válasszon Suite-munkafát"));
        if (selected is not null)
            await SelectRepositoryAsync(selected, preferOpened: true);
    }

    private async Task SelectRepositoryAsync(string path, bool preferOpened)
    {
        repositoryChange?.Cancel();
        using var change = new CancellationTokenSource();
        repositoryChange = change;
        var currentBefore = repository;
        var changed = !SamePath(currentBefore, path) || worktree is null;
        if (changed)
        {
            repository = path;
            worktrees = [];
            worktree = null;
            catalog = null;
            ++catalogGeneration;
            watcher?.Dispose();
            watcher = null;
            RefreshSelectors();
            RefreshActions();
        }

        try
        {
            var listing = await git.ListAsync(path, change.Token);
            if (change.IsCancellationRequested)
                return;
            error = null;
            repository = listing.RepositoryRoot;
            var persisted = Settings.Repositories.FirstOrDefault(item => SamePath(item.Root, repository))?.LastWorktree;
            var selectedPath = preferOpened ? listing.OpenedPath : persisted ?? listing.OpenedPath;
            var selected = listing.Worktrees.FirstOrDefault(tree => SamePath(tree.Path, selectedPath));
            if (selected is null)
            {
                selected = new GitWorktree(selectedPath, null, "", false, false,
                    Localize("The saved worktree is unavailable.", "A mentett munkafa nem érhető el."));
                worktrees = [.. listing.Worktrees, selected];
            }
            else
            {
                worktrees = listing.Worktrees;
            }

            var reselect = !SamePath(selected.Path, worktree?.Path) || selected.IsAvailable != worktree?.IsAvailable ||
                !SamePath(currentBefore, repository);
            if (reselect)
                await UseWorktreeAsync(selected, remember: true);
            else
            {
                worktree = selected;
                RefreshSelectors();
                RefreshActions();
            }
        }
        catch (OperationCanceledException) when (change.IsCancellationRequested)
        {
        }
        catch (Exception ex)
        {
            if (change.IsCancellationRequested)
                return;
            var missingPath = Settings.Repositories.FirstOrDefault(item => SamePath(item.Root, path))?.LastWorktree ?? path;
            var unavailable = new GitWorktree(missingPath, null, "", false, false, ex.Message);
            worktrees = [unavailable];
            error = $"{Localize("Worktrees could not be loaded", "A munkafákat nem sikerült betölteni")} · {ex.Message}";
            await UseWorktreeAsync(unavailable, remember: false);
        }
        finally
        {
            if (ReferenceEquals(repositoryChange, change))
                repositoryChange = null;
            RefreshStatus();
        }
    }

    private async Task UseWorktreeAsync(GitWorktree selected, bool remember)
    {
        watcher?.Dispose();
        worktree = selected;
        catalog = null;
        ++catalogGeneration;
        watcher = selected.IsAvailable ? new CheckoutWatcher(selected.Path, change =>
            Dispatcher.UIThread.Post(() =>
            {
                if (SamePath(worktree?.Path, selected.Path))
                    RequestChanges(change);
            })) : null;
        if (remember && repository is not null)
        {
            Settings.RememberRepository(repository, selected.Path);
            SaveSession();
        }

        RefreshSelectors();
        RefreshActions();
        if (selected.IsAvailable)
            await ReloadCatalogAsync();
    }

    private async Task ReloadCatalogAsync()
    {
        var generation = ++catalogGeneration;
        if (worktree is not { IsAvailable: true } current)
            return;
        var refreshed = await Task.Run(() => SuiteCatalog.Load(current.Path));
        if (generation != catalogGeneration)
            return;

        catalog = refreshed;
        RefreshActions();
    }

    private void RequestChanges(CheckoutChange changes) => pendingChanges |= changes;

    private async Task TickAsync()
    {
        if (shutdown)
            return;
        RefreshStatus();
        var changes = pendingChanges;
        pendingChanges = 0;
        if (DateTime.UtcNow >= nextFallbackRefresh)
        {
            nextFallbackRefresh = DateTime.UtcNow.AddSeconds(4);
            changes |= CheckoutChange.Outputs;
            if (worktree is { } current && current.IsAvailable != Directory.Exists(current.Path))
                changes |= CheckoutChange.Worktrees;
        }

        if ((changes & CheckoutChange.Outputs) != 0)
            RefreshActions();
        if ((changes & CheckoutChange.Worktrees) != 0 && repository is { } root && repositoryChange is null)
            await SelectRepositoryAsync(root, preferOpened: false);
        if ((changes & CheckoutChange.Manifest) != 0)
            await ReloadCatalogAsync();
    }

    private void RefreshCheckoutActions(string active, bool worktreeReady)
    {
        var rootVersion = catalog?.Version;
        version.Text = rootVersion ?? "";
        version.Watermark = catalog is null ? Localize("Unavailable", "Nem érhető el") :
            rootVersion is null ? Localize("Version unavailable", "A verzió nem érhető el") : "";
        var versionInfo = $"{catalog?.ManifestPath ?? (active.Length > 0 ? Path.Combine(active, "suite.yaml") : "")}\nversion";
        if (rootVersion is null)
            versionInfo += "\n" + Localize("The root version cannot be read.", "A gyökérszintű verzió nem olvasható.") +
                (catalog?.VersionError is { } detail ? "\n" + detail : "");
        DesktopUi.Describe(version, Localize("Suite version", "Suite-verzió"), versionInfo);
        DesktopUi.Describe(versionCopy, Localize("Copy Suite version", "A Suite-verzió másolása"), versionInfo);
        versionCopy.IsEnabled = rootVersion is not null;
        pins.IsEnabled = worktreeReady;
        var manifest = ManifestPath(active);
        var editLabel = Localize("Edit suite.yaml", "A suite.yaml szerkesztése");
        var manifestReady = manifest is not null && File.Exists(manifest);
        DesktopUi.Describe(editManifest, editLabel, Details(editLabel,
            Localize("Opens the file in its default editor.", "A fájl megnyitása az alapértelmezett szerkesztőben."), manifest,
            manifestReady ? null : Localize("suite.yaml was not found in this worktree.", "Ebben a munkafában nincs suite.yaml.")));
        editManifest.IsEnabled = manifestReady;
        var revealLabel = Localize("Reveal in File Explorer", "Megnyitás a Fájlkezelőben");
        DesktopUi.Describe(revealWorktree, revealLabel, Details(revealLabel, active,
            worktreeReady ? null : DesktopLabels.BuildIssueText(ui, BuildIssue.MissingWorktree)));
        revealWorktree.IsEnabled = worktreeReady;
        var copyLabel = Localize("Copy worktree path", "Munkafa útvonalának másolása");
        DesktopUi.Describe(copyWorktreePath, copyLabel, Details(copyLabel, active));
        copyWorktreePath.IsEnabled = !string.IsNullOrWhiteSpace(active);
        var gitTarget = ExternalTools.ResolveGitClient(Settings.GitClient, active);
        var gitName = Settings.GitClient.Kind == GitClientKind.SourceGit ? "SourceGit" :
            Settings.GitClient.Executable is { Length: > 0 } custom ? Path.GetFileNameWithoutExtension(custom) :
            Localize("Git client", "Git-kliens");
        var gitText = $"{Localize("Open in", "Megnyitás ezzel")} {gitName}";
        DesktopUi.Describe(gitUi, gitText, Details(gitText, active, gitTarget.Path,
            DesktopLabels.LaunchIssueText(ui, gitTarget.Issue)));
        gitUi.IsEnabled = worktreeReady;
        var maintenanceIssue = MaintenanceIssue(active);
        DesktopUi.Describe(cleanup, Localize("Worktree maintenance", "Munkafa karbantartása"),
            Details(Localize("Clear cache or target", "A cache vagy a target törlése"), active, maintenanceIssue));
        cleanup.IsEnabled = worktreeReady && maintenanceIssue is null;
    }

    private async Task RevealWorktreeAsync()
    {
        if (worktree is not { IsAvailable: true } current)
            return;
        await LaunchAsync(() => ExternalTools.OpenWorktreeFolder(current.Path),
            Localize("Cannot open worktree folder", "A munkafa mappája nem nyitható meg"), current.Path);
        RefreshActions();
    }

    private async Task OpenGitAsync()
    {
        var active = worktree?.Path ?? "";
        var target = ExternalTools.ResolveGitClient(Settings.GitClient, active);
        if (target.Issue == LaunchIssue.ToolMissing)
        {
            if (await ui.Question(this, Localize("Git client unavailable", "A Git-kliens nem érhető el"),
                    Details(DesktopLabels.LaunchIssueText(ui, target.Issue), target.Path, active),
                    Localize("Open Settings", "Beállítások megnyitása")))
                await OpenSettingsAsync(true);
            return;
        }

        await LaunchAsync(target.Launch, Localize("Cannot open Git client", "A Git-kliens nem nyitható meg"), target.Path);
    }

    private string? ManifestPath(string active) =>
        catalog?.ManifestPath ?? (active.Length > 0 ? Path.Combine(active, "suite.yaml") : null);

    private async Task EditManifestAsync()
    {
        if (ManifestPath(worktree?.Path ?? "") is not { } manifest)
            return;
        await LaunchAsync(() => ExternalTools.OpenInDefaultEditor(manifest),
            Localize("Cannot open suite.yaml", "A suite.yaml nem nyitható meg"), manifest);
    }

    private async Task OpenPinsAsync()
    {
        if (worktree is not { IsAvailable: true } current)
            return;
        if (await PinsDialog.ShowAsync(this, ui, current.Path, Settings.WorkingSettings.Goal)
            && SamePath(current.Path, worktree?.Path))
        {
            await ReloadCatalogAsync();
        }
    }

    private string? MaintenanceIssue(string path)
    {
        if (path.Length == 0 || !Directory.Exists(path))
            return Localize("Select an available worktree.", "Válasszon egy elérhető munkafát.");
        if (!File.Exists(Path.Combine(path, "suite.yaml")))
            return Localize("Select a worktree containing suite.yaml.", "Válasszon suite.yaml fájlt tartalmazó munkafát.");
        if (maintenance.ContainsKey(path))
            return Localize("Cleanup is already running in this worktree.", "Ebben a munkafában már folyamatban van tisztítás.");
        if (SamePath(path, runner.ActiveRun?.Context.Invocation.WorkingDirectory))
            return Localize("Wait for the build in this worktree to finish.", "Várja meg a build befejezését ebben a munkafában.");
        return null;
    }

    private void OpenCleanupMenu()
    {
        if (worktree?.Path is not { } root)
            return;
        var choices = DesktopUi.Vertical(5);
        var menu = new Flyout { Content = choices };
        Add(WorktreeFolder.Cache, Localize("Clear cache…", "A cache törlése…"));
        Add(WorktreeFolder.Target, Localize("Clear target…", "A target törlése…"));
        menu.ShowAt(cleanup);
        choices.Children.OfType<Button>().FirstOrDefault()?.Focus();

        void Add(WorktreeFolder folder, string label)
        {
            var target = WorktreeMaintenance.GetDirectory(root, folder);
            var item = ui.Button(label);
            item.HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Stretch;
            item.IsEnabled = MaintenanceIssue(root) is null;
            DesktopUi.Describe(item, label, target);
            item.Click += async (_, _) =>
            {
                menu.Hide();
                await ClearAsync(root, folder, target, label);
            };
            choices.Children.Add(item);
        }
    }

    private async Task ClearAsync(string root, WorktreeFolder folder, string target, string label)
    {
        if (MaintenanceIssue(root) is { } blocked)
        {
            await ui.Notice(this, label, Details(target, blocked));
            return;
        }

        if (!await ui.Question(this, label, Details(Localize("Delete this folder and its contents?", "Törli ezt a mappát és a teljes tartalmát?"), target),
                Localize("Delete folder", "Mappa törlése")))
            return;

        if (!maintenance.TryAdd(root, target))
            return;
        RefreshStatus();
        RefreshActions();
        try
        {
            var clearing = WorktreeMaintenance.ClearAsync(root, folder, runner);
            PreferencesChanged?.Invoke();
            await clearing;
            lastCleanup = new CleanupResult(target, null);
        }
        catch (Exception ex)
        {
            lastCleanup = new CleanupResult(target, ex.Message);
        }
        finally
        {
            maintenance.Remove(root);
            RefreshStatus();
            PreferencesChanged?.Invoke();
            RefreshActions();
        }
    }
}
