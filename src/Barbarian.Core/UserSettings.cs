namespace Barbarian.Core;

public enum AppTheme { System, Light, Dark }

public enum AppAccent { Green, Orange, Blue, Teal, Purple, Pink, Gray, System }
public enum AccentIntensity { High, Medium, Low }
public enum AppLanguage { English, Hungarian }

public enum NotificationMode { AllCompletions, FailuresOnly, Off }

public enum CommandShell { Cmd, PowerShell }

public enum BackgroundImage { None, Highlands, Sunset, Shepherd }

public enum GitClientKind { SourceGit, Custom }

public sealed record GitClientSettings
{
    public GitClientKind Kind { get; init; }

    public string? Executable { get; init; }

    public string[] Arguments { get; init; } = ["{worktree}"];
}

public sealed record RecentRepository(string Root, string? LastWorktree);

public sealed record WindowBounds(double X, double Y, double Width, double Height, bool Maximized = false)
{
    public bool UsesCompactLayout { get; init; }
}

public sealed class UserSettings
{
    public AppTheme Theme { get; set; } = AppTheme.System;

    public AppAccent AccentColor { get; set; } = AppAccent.Orange;

    public AccentIntensity ColorIntensity { get; set; } = AccentIntensity.Medium;

    public AppLanguage Language { get; set; } = AppLanguage.English;

    public int FontSize { get; set; } = 14;

    public BackgroundImage Background { get; set; } = BackgroundImage.Highlands;

    public const int DefaultVisibleProfiles = 4;

    public const int MaxVisibleProfiles = 50;

    /// <summary>How many saved profiles fit in the list before it scrolls.</summary>
    public int VisibleProfiles { get; set; } = DefaultVisibleProfiles;

    public CommandShell CommandShell { get; set; } = CommandShell.Cmd;

    public WindowBounds? WindowBounds { get; set; }

    public bool LogExpanded { get; set; } = true;

    public bool LaunchWhenFinished { get; set; }

    public bool StartAtSignIn { get; set; }

    public bool CloseToTray { get; set; }

    public NotificationMode Notifications { get; set; } = NotificationMode.AllCompletions;

    public bool StartHidden { get; set; }

    public string? LastAttemptedUpdateVersion { get; set; }

    public string BariPath { get; set; } = "";

    public string? BinaryRepositoryPath { get; set; }

    public string? ActiveRepository { get; set; }

    public List<RecentRepository> Repositories { get; set; } = [];

    public List<BuildProfile> Profiles { get; set; } = [];

    private BariOperation runMode = BariOperation.Build;

    public BariOperation RunMode
    {
        get => runMode;
        set => runMode = BuildSettings.IsRunMode(value) ? value : BariOperation.Build;
    }

    public BuildSettings WorkingSettings { get; set; } = new();

    public GitClientSettings GitClient { get; set; } = new();

    public void RememberRepository(string root, string? worktree)
    {
        var repositoryRoot = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root));
        var selectedPath = worktree is null ? null : Path.TrimEndingDirectorySeparator(Path.GetFullPath(worktree));
        Repositories.RemoveAll(item => string.Equals(item.Root, repositoryRoot, StringComparison.OrdinalIgnoreCase));
        Repositories.Insert(0, new RecentRepository(repositoryRoot, selectedPath));
        ActiveRepository = repositoryRoot;
    }
}
