namespace Barbarian.Core;

[Flags]
public enum CheckoutChange { Manifest = 1, Outputs = 2, Worktrees = 4 }

public sealed class CheckoutWatcher : IDisposable
{
    private readonly object sync = new();
    private readonly string root;
    private readonly Action<CheckoutChange> onChange;
    private FileSystemWatcher? rootWatcher;
    private FileSystemWatcher? targetWatcher;
    private readonly List<FileSystemWatcher> gitWatchers = [];
    private bool disposed;

    public CheckoutWatcher(string worktree, Action<CheckoutChange> onChange)
    {
        root = Path.GetFullPath(worktree);
        this.onChange = onChange;
        lock (sync)
        {
            rootWatcher = Watch(root, false, RootChanged);
            RefreshTargetWatcher();
            RefreshGitWatchers();
        }
    }

    private void RootChanged(string path, string? oldPath)
    {
        var change = (CheckoutChange)0;
        lock (sync)
        {
            if (disposed)
            {
                return;
            }

            if (Matches(path, oldPath, "suite.yaml"))
            {
                change |= CheckoutChange.Manifest;
            }
            if (Matches(path, oldPath, "target"))
            {
                RefreshTargetWatcher();
                change |= CheckoutChange.Outputs;
            }
            if (Matches(path, oldPath, ".git"))
            {
                RefreshGitWatchers();
                change |= CheckoutChange.Worktrees;
            }
        }

        if (change != 0)
        {
            BuildEvents.Raise(onChange, change);
        }
    }

    private void RefreshTargetWatcher()
    {
        var target = Path.Combine(root, "target");
        targetWatcher?.Dispose();
        targetWatcher = Watch(target, true, (_, _) => BuildEvents.Raise(onChange, CheckoutChange.Outputs));
    }

    private void RefreshGitWatchers()
    {
        foreach (var watcher in gitWatchers)
        {
            watcher.Dispose();
        }
        gitWatchers.Clear();

        try
        {
            var metadata = Path.Combine(root, ".git");
            if (File.Exists(metadata))
            {
                var pointer = File.ReadAllText(metadata).TrimEnd('\r', '\n');
                const string prefix = "gitdir: ";
                if (!pointer.StartsWith(prefix, StringComparison.Ordinal))
                {
                    return;
                }

                metadata = Path.GetFullPath(pointer[prefix.Length..], root);
            }

            var commonPath = Path.Combine(metadata, "commondir");
            var common = File.Exists(commonPath)
                ? Path.GetFullPath(File.ReadAllText(commonPath).TrimEnd('\r', '\n'), metadata)
                : metadata;
            foreach (var directory in new[] { metadata, common }.Distinct(StringComparer.OrdinalIgnoreCase))
            {
                AddGitWatcher(directory, false, (path, oldPath) =>
                {
                    if (Matches(path, oldPath, "HEAD") || Matches(path, oldPath, "worktrees"))
                    {
                        if (Matches(path, oldPath, "worktrees"))
                        {
                            lock (sync)
                            {
                                if (!disposed)
                                {
                                    RefreshGitWatchers();
                                }
                            }
                        }

                        BuildEvents.Raise(onChange, CheckoutChange.Worktrees);
                    }
                });
            }

            AddGitWatcher(Path.Combine(common, "worktrees"), true, (path, oldPath) =>
            {
                if (Matches(path, oldPath, "HEAD") || Matches(path, oldPath, "gitdir") ||
                    Path.GetDirectoryName(path) == Path.Combine(common, "worktrees"))
                {
                    BuildEvents.Raise(onChange, CheckoutChange.Worktrees);
                }
            });
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException)
        {
        }
    }

    private void AddGitWatcher(string directory, bool recursive, Action<string, string?> changed)
    {
        if (Watch(directory, recursive, changed) is { } watcher)
        {
            gitWatchers.Add(watcher);
        }
    }

    private FileSystemWatcher? Watch(string directory, bool recursive, Action<string, string?> changed)
    {
        if (!Directory.Exists(directory))
        {
            return null;
        }

        FileSystemWatcher? watcher = null;
        try
        {
            watcher = new FileSystemWatcher(directory)
            {
                IncludeSubdirectories = recursive,
                NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.LastWrite
            };
            watcher.Changed += (_, args) => changed(args.FullPath, null);
            watcher.Created += (_, args) => changed(args.FullPath, null);
            watcher.Deleted += (_, args) => changed(args.FullPath, null);
            watcher.Renamed += (_, args) => changed(args.FullPath, args.OldFullPath);
            watcher.Error += (_, _) => WatcherError();
            watcher.EnableRaisingEvents = true;
            return watcher;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException)
        {
            watcher?.Dispose();
            return null;
        }
    }

    private void WatcherError()
    {
        lock (sync)
        {
            if (disposed)
            {
                return;
            }

            targetWatcher?.Dispose();
            targetWatcher = null;
            RefreshTargetWatcher();
            RefreshGitWatchers();
        }

        BuildEvents.Raise(onChange, CheckoutChange.Manifest | CheckoutChange.Outputs | CheckoutChange.Worktrees);
    }

    private static bool Matches(string path, string? oldPath, string name) =>
        string.Equals(Path.GetFileName(path), name, StringComparison.OrdinalIgnoreCase) ||
        string.Equals(Path.GetFileName(oldPath), name, StringComparison.OrdinalIgnoreCase);

    public void Dispose()
    {
        lock (sync)
        {
            if (disposed)
            {
                return;
            }

            disposed = true;
            rootWatcher?.Dispose();
            targetWatcher?.Dispose();
            foreach (var watcher in gitWatchers)
            {
                watcher.Dispose();
            }
            gitWatchers.Clear();
        }
    }
}
