using System.Diagnostics;
using System.Text;

namespace Barbarian.Core;

public sealed record GitWorktree(string Path, string? Branch, string Commit, bool IsDetached, bool IsAvailable, string? Error)
{
    public string FolderName
    {
        get
        {
            var name = System.IO.Path.GetFileName(System.IO.Path.TrimEndingDirectorySeparator(Path));
            return string.IsNullOrEmpty(name) ? Path : name;
        }
    }

    public string Revision => Branch ?? (Commit.Length > 8 ? Commit[..8] : Commit);

    public string DisplayName => string.IsNullOrEmpty(Revision) ? FolderName : $"{Revision} — {FolderName}";
}

public sealed record WorktreeListing(string RepositoryRoot, string OpenedPath, IReadOnlyList<GitWorktree> Worktrees);

public sealed class GitWorktreeService
{
    private readonly string gitExecutable;

    public GitWorktreeService(string gitExecutable = "git")
    {
        this.gitExecutable = gitExecutable;
    }

    public async Task<WorktreeListing> ListAsync(string repository, CancellationToken cancellationToken = default)
    {
        var path = Path.GetFullPath(repository);
        var porcelain = await RunGitAsync(path, ["worktree", "list", "--porcelain", "-z"], cancellationToken).ConfigureAwait(false);
        var worktrees = ParsePorcelain(porcelain);
        if (worktrees.Count == 0)
        {
            throw new InvalidOperationException("Git did not report a working checkout.");
        }

        const string worktreeField = "worktree ";
        var repositoryRoot = porcelain.StartsWith(worktreeField, StringComparison.Ordinal)
            ? NormalizePath(porcelain[worktreeField.Length..porcelain.IndexOf('\0')])
            : worktrees[0].Path;
        if (string.Equals(repositoryRoot, path, StringComparison.OrdinalIgnoreCase) && worktrees[0].Path != repositoryRoot)
        {
            return new WorktreeListing(repositoryRoot, path, worktrees);
        }

        var opened = await RunGitAsync(path, ["rev-parse", "--show-toplevel"], cancellationToken).ConfigureAwait(false);
        return new WorktreeListing(repositoryRoot, NormalizePath(opened.TrimEnd('\r', '\n')), worktrees);
    }

    public static IReadOnlyList<GitWorktree> ParsePorcelain(string output, Func<string, bool>? isAvailable = null)
    {
        isAvailable ??= Directory.Exists;
        var worktrees = new List<GitWorktree>();
        string? path = null;
        string? branch = null;
        string? unavailableReason = null;
        var commit = "";
        var detached = false;
        var bare = false;

        foreach (var token in output.Split('\0'))
        {
            var separator = token.IndexOf(' ');
            var key = separator < 0 ? token : token[..separator];
            var value = separator < 0 ? "" : token[(separator + 1)..];
            switch (key)
            {
                case "worktree":
                    AppendRecord();
                    path = NormalizePath(value);
                    break;
                case "HEAD":
                    commit = value;
                    break;
                case "branch":
                    const string heads = "refs/heads/";
                    branch = value.StartsWith(heads, StringComparison.Ordinal) ? value[heads.Length..] : value;
                    break;
                case "detached":
                    detached = true;
                    break;
                case "bare":
                    bare = true;
                    break;
                case "prunable":
                    unavailableReason = string.IsNullOrEmpty(value) ? "Git marked this worktree as prunable." : value;
                    break;
                case "":
                    AppendRecord();
                    break;
            }
        }

        AppendRecord();
        return worktrees.AsReadOnly();

        void AppendRecord()
        {
            if (path is not null && !bare)
            {
                var exists = isAvailable(path);
                worktrees.Add(new GitWorktree(path, branch, commit, detached, exists,
                    exists ? null : unavailableReason ?? "The worktree directory is unavailable."));
            }

            path = null;
            branch = null;
            unavailableReason = null;
            commit = "";
            detached = false;
            bare = false;
        }
    }

    private async Task<string> RunGitAsync(string path, string[] arguments, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var startInfo = new ProcessStartInfo(ExternalTools.ResolveExecutable(gitExecutable) ?? gitExecutable)
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
            CreateNoWindow = true
        };
        startInfo.ArgumentList.Add("-C");
        startInfo.ArgumentList.Add(path);
        foreach (var argument in arguments)
        {
            startInfo.ArgumentList.Add(argument);
        }

        using var process = Process.Start(startInfo) ?? throw new InvalidOperationException("Git did not start.");
        using var registration = cancellationToken.Register(() =>
        {
            try
            {
                process.Kill(entireProcessTree: true);
            }
            catch (Exception exception) when (exception is InvalidOperationException or System.ComponentModel.Win32Exception)
            {
            }
        });
        var output = process.StandardOutput.ReadToEndAsync(cancellationToken);
        var error = process.StandardError.ReadToEndAsync(cancellationToken);
        await Task.WhenAll(process.WaitForExitAsync(cancellationToken), output, error).ConfigureAwait(false);

        if (process.ExitCode != 0)
        {
            var reason = (await error.ConfigureAwait(false)).TrimEnd();
            throw new InvalidOperationException(reason.Length == 0 ? $"Git exited with code {process.ExitCode}." : reason);
        }

        return await output.ConfigureAwait(false);
    }

    private static string NormalizePath(string path) => Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
}
