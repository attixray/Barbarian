namespace Barbarian.Core;

public enum WorktreeFolder { Cache, Target }

public static class WorktreeMaintenance
{
    public static string GetDirectory(string worktreeRoot, WorktreeFolder folder)
    {
        if (string.IsNullOrWhiteSpace(worktreeRoot) || !Path.IsPathFullyQualified(worktreeRoot))
            throw new ArgumentException("Select a Suite worktree.", nameof(worktreeRoot));

        var root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(worktreeRoot));
        if (string.Equals(root, Path.GetPathRoot(root), StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("The selected worktree must be a project directory.", nameof(worktreeRoot));

        var leaf = folder switch
        {
            WorktreeFolder.Cache => "cache",
            WorktreeFolder.Target => "target",
            _ => throw new ArgumentOutOfRangeException(nameof(folder))
        };
        return Path.Combine(root, leaf);
    }

    public static Task ClearAsync(string worktreeRoot, WorktreeFolder folder, BuildRunner runner)
    {
        var path = GetDirectory(worktreeRoot, folder);
        var worktree = Path.GetDirectoryName(path)!;
        return runner.RunMaintenanceAsync(worktree, () => ClearDirectory(worktree, path));
    }

    private static void ClearDirectory(string worktree, string path)
    {
        if (!File.Exists(Path.Combine(worktree, "suite.yaml")))
            throw new IOException("The selected worktree no longer contains suite.yaml.");

        FileAttributes attributes;
        try { attributes = File.GetAttributes(path); }
        catch (FileNotFoundException) { return; }
        catch (DirectoryNotFoundException) { return; }

        if (!attributes.HasFlag(FileAttributes.Directory) || attributes.HasFlag(FileAttributes.ReparsePoint))
            throw new IOException($"Expected a regular directory at {path}.");

        // Detach the complete old tree before deleting it. A later build will only
        // ever see an empty/missing cache or target, even if a locked file survives.
        var retired = Path.Combine(worktree, $".barbarian-clear-{Path.GetFileName(path)}-{Guid.NewGuid():N}");
        Directory.Move(path, retired);
        try
        {
            // The .NET recursive delete unlinks child reparse points without following them.
            Directory.Delete(retired, recursive: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new IOException($"Cleared {path}, but some old files remain in {retired}. {ex.Message}", ex);
        }
    }
}
