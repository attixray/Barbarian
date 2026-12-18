using System.ComponentModel;
using System.Diagnostics;

namespace Barbarian.Core;

public enum LaunchIssue
{
    None, MissingWorktree, MissingProduct, NoStartup, MultipleStartups, InvalidPath, FileMissing, ToolMissing
}

public sealed record LaunchTarget(string? Path, string? WorkingDirectory, LaunchIssue Issue)
{
    public IReadOnlyList<string> Arguments { get; init; } = Array.Empty<string>();

    public bool IsAvailable => Issue == LaunchIssue.None;

    public void Launch()
    {
        if (!IsAvailable || !File.Exists(Path))
        {
            throw new FileNotFoundException("The selected executable could not be found.", Path);
        }

        ExternalTools.StartExecutable(Path!, WorkingDirectory, Arguments);
    }
}

public static class ExternalTools
{
    public static string? ResolveBariPath(string? configuredPath)
    {
        if (!string.IsNullOrWhiteSpace(configuredPath))
        {
            return ResolveExecutable(configuredPath);
        }

        var onPath = ResolveExecutable("bari.exe");
        var systemRoot = Path.GetPathRoot(Environment.SystemDirectory);
        return onPath ?? (string.IsNullOrWhiteSpace(systemRoot)
            ? null
            : ResolveExecutable(Path.Combine(systemRoot, "Bari", "bari.exe")));
    }

    public static string? ResolveExecutable(string? name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return null;
        }

        var expanded = Environment.ExpandEnvironmentVariables(name.Trim().Trim('"'));
        if (Path.IsPathRooted(expanded) || expanded.Contains('/') || expanded.Contains('\\'))
        {
            return File.Exists(expanded) ? Path.GetFullPath(expanded) : null;
        }

        var names = OperatingSystem.IsWindows() && !Path.HasExtension(expanded)
            ? new[] { expanded + ".exe", expanded }
            : new[] { expanded };
        var searchPath = Environment.GetEnvironmentVariable("PATH") ?? "";
        foreach (var pathEntry in searchPath.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
        {
            var directory = Environment.ExpandEnvironmentVariables(pathEntry.Trim().Trim('"'));
            if (!Path.IsPathFullyQualified(directory))
            {
                continue;
            }

            foreach (var candidate in names)
            {
                var path = Path.Combine(directory, candidate);
                if (File.Exists(path))
                {
                    return path;
                }
            }
        }

        return null;
    }

    public static LaunchTarget ResolveGitClient(GitClientSettings settings, string worktree)
    {
        if (!Directory.Exists(worktree))
        {
            return new LaunchTarget(null, worktree, LaunchIssue.MissingWorktree);
        }

        var folder = Path.GetFullPath(worktree);
        var configured = settings.Executable;
        var executable = ResolveExecutable(configured);
        if (string.IsNullOrWhiteSpace(configured) && settings.Kind == GitClientKind.SourceGit)
        {
            var localApplicationData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            configured = Path.Combine(localApplicationData, "SourceGit", "SourceGit.exe");
            executable = ResolveExecutable(configured) ?? ResolveExecutable("SourceGit.exe");
        }

        var templates = settings.Arguments ?? [];
        if (settings.Kind == GitClientKind.SourceGit &&
            !string.Equals(templates.FirstOrDefault(), "{worktree}", StringComparison.Ordinal))
        {
            templates = ["{worktree}", .. templates];
        }

        return new LaunchTarget(executable ?? configured, folder, executable is null ? LaunchIssue.ToolMissing : LaunchIssue.None)
        {
            Arguments = Array.AsReadOnly(templates.Select(template => template.Replace("{worktree}", folder, StringComparison.Ordinal)).ToArray())
        };
    }

    public static string? ProductOutputDirectory(string? worktree, string? product) =>
        !string.IsNullOrWhiteSpace(worktree) && IsSingleSegment(product)
            ? Path.GetFullPath(Path.Combine(worktree, "target", product!.Trim())) : null;

    public static LaunchTarget ResolveProduct(string worktree, BuildSettings settings, SuiteProduct? product)
    {
        if (string.IsNullOrWhiteSpace(worktree))
        {
            return new LaunchTarget(null, null, LaunchIssue.MissingWorktree);
        }
        var output = ProductOutputDirectory(worktree, settings.Product);
        if (output is null)
        {
            return new LaunchTarget(null, null, LaunchIssue.MissingProduct);
        }

        var relative = settings.StartupOverride?.Trim();
        if (string.IsNullOrEmpty(relative))
        {
            var startups = product?.Startups ?? [];
            if (startups.Count != 1)
            {
                var issue = product is null
                    ? LaunchIssue.MissingProduct
                    : startups.Count == 0 ? LaunchIssue.NoStartup : LaunchIssue.MultipleStartups;
                return new LaunchTarget(null, output, issue);
            }

            relative = StartupExecutableName(startups[0]);
        }

        return FindFile(output, relative, ".exe");
    }

    public static string StartupExecutableName(string startup) =>
        startup.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? startup : startup + ".exe";

    public static LaunchTarget ResolveSolution(string worktree, BuildSettings settings)
    {
        if (string.IsNullOrWhiteSpace(worktree))
        {
            return new LaunchTarget(null, null, LaunchIssue.MissingWorktree);
        }

        var target = Path.GetFullPath(Path.Combine(worktree, "target"));
        if (!string.IsNullOrWhiteSpace(settings.SolutionOverride))
        {
            return FindFile(target, settings.SolutionOverride.Trim(), ".sln");
        }

        if (!IsSingleSegment(settings.Product))
        {
            return new LaunchTarget(null, target, LaunchIssue.MissingProduct);
        }

        var product = settings.Product.Trim();
        // Automatic prefers the tests solution only for profiles that run tests; otherwise a stale
        // -withtests.sln left over from another profile would be opened for a test-free profile.
        var tryWithTests = settings.SolutionVariant == BariSolutionVariant.WithTests ||
            (settings.SolutionVariant == BariSolutionVariant.Automatic && settings.RunTestsAfterBuild);
        if (tryWithTests)
        {
            var withTests = FindFile(target, product + "-withtests.sln", ".sln");
            if (withTests.IsAvailable || settings.SolutionVariant == BariSolutionVariant.WithTests)
            {
                return withTests;
            }
        }

        var plain = FindFile(target, product + ".sln", ".sln");
        if (!plain.IsAvailable && settings.SolutionVariant == BariSolutionVariant.Automatic && !tryWithTests)
        {
            // bari may generate only the tests solution for a product that declares tests.
            var withTests = FindFile(target, product + "-withtests.sln", ".sln");
            if (withTests.IsAvailable)
            {
                return withTests;
            }
        }

        return plain;
    }

    public static void OpenSolution(LaunchTarget solution)
    {
        if (!solution.IsAvailable || !File.Exists(solution.Path))
        {
            throw new FileNotFoundException("The generated solution could not be found.", solution.Path);
        }

        Exception? launchFailure = null;
        foreach (var launcher in FindVisualStudioLaunchers())
        {
            try
            {
                StartExecutable(launcher, solution.WorkingDirectory, [solution.Path!]);
                return;
            }
            catch (Exception exception) when (exception is Win32Exception or InvalidOperationException)
            {
                launchFailure = exception;
            }
        }

        throw new InvalidOperationException($"Visual Studio could not open {solution.Path}.", launchFailure);
    }

    public static void OpenOutputFolder(LaunchTarget product, string? outputDirectory = null)
    {
        if (product.IsAvailable && File.Exists(product.Path))
        {
            var explorer = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe");
            StartExecutable(explorer, product.WorkingDirectory, ["/select,", product.Path]);
            return;
        }

        OpenDirectory(outputDirectory ?? product.WorkingDirectory);
    }

    public static void OpenWorktreeFolder(string worktree) => OpenDirectory(worktree);

    /// <summary>Opens a file with the program Windows associates with its extension, or asks which one to use.</summary>
    public static void OpenInDefaultEditor(string file)
    {
        if (string.IsNullOrWhiteSpace(file) || !Path.IsPathFullyQualified(file) || !File.Exists(file))
            throw new FileNotFoundException("The file could not be found.", file);

        var path = Path.GetFullPath(file);
        var startInfo = new ProcessStartInfo(path)
        {
            WorkingDirectory = Path.GetDirectoryName(path) ?? "",
            UseShellExecute = true
        };
        try
        {
            using var process = Process.Start(startInfo);
        }
        catch (Win32Exception exception) when (exception.NativeErrorCode == NoAssociation)
        {
            // Without a registered editor Windows can still offer its "Open with" chooser.
            startInfo.Verb = "openas";
            using var process = Process.Start(startInfo);
        }
    }

    private const int NoAssociation = 1155;

    private static void OpenDirectory(string? directory)
    {
        if (string.IsNullOrWhiteSpace(directory) || !Path.IsPathFullyQualified(directory) || !Directory.Exists(directory))
            throw new DirectoryNotFoundException(directory);

        var path = Path.GetFullPath(directory);
        var explorer = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe");
        StartExecutable(explorer, path, [path]);
    }

    internal static void StartExecutable(string executable, string? workingDirectory, IReadOnlyList<string> arguments)
    {
        var startInfo = new ProcessStartInfo(executable)
        {
            WorkingDirectory = workingDirectory ?? "",
            UseShellExecute = false
        };
        foreach (var argument in arguments)
        {
            startInfo.ArgumentList.Add(argument);
        }

        using var process = Process.Start(startInfo) ?? throw new InvalidOperationException($"Could not start {executable}.");
    }

    private static LaunchTarget FindFile(string directory, string relative, string extension)
    {
        try
        {
            relative = relative.Replace('\\', Path.DirectorySeparatorChar).Replace('/', Path.DirectorySeparatorChar);
            if (Path.IsPathRooted(relative) || relative.Contains(':') ||
                !relative.EndsWith(extension, StringComparison.OrdinalIgnoreCase))
            {
                return new LaunchTarget(Path.Combine(directory, relative), directory, LaunchIssue.InvalidPath);
            }

            var path = Path.GetFullPath(relative, directory);
            var fromRoot = Path.GetRelativePath(directory, path);
            if (fromRoot == ".." || fromRoot.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal) ||
                Path.IsPathRooted(fromRoot))
            {
                return new LaunchTarget(path, directory, LaunchIssue.InvalidPath);
            }

            return new LaunchTarget(path, Path.GetDirectoryName(path), File.Exists(path) ? LaunchIssue.None : LaunchIssue.FileMissing);
        }
        catch (Exception exception) when (exception is ArgumentException or IOException or NotSupportedException)
        {
            return new LaunchTarget(relative, directory, LaunchIssue.InvalidPath);
        }
    }

    private static bool IsSingleSegment(string? value) =>
        !string.IsNullOrWhiteSpace(value) && value.Trim() is not ("." or "..") &&
        value.IndexOfAny(['\\', '/', ':']) < 0 && value.IndexOfAny(Path.GetInvalidFileNameChars()) < 0;

    private static IEnumerable<string> FindVisualStudioLaunchers()
    {
        var programFilesFolders = new[]
        {
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles)
        }.Where(path => !string.IsNullOrEmpty(path)).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();

        foreach (var folder in programFilesFolders)
        {
            var selector = Path.Combine(folder, "Common Files", "Microsoft Shared", "MSEnv", "VSLauncher.exe");
            if (File.Exists(selector))
            {
                yield return selector;
            }
        }

        var onPath = ResolveExecutable("devenv.exe");
        if (onPath is not null)
        {
            yield return onPath;
        }

        foreach (var folder in programFilesFolders)
        {
            var vswhere = Path.Combine(folder, "Microsoft Visual Studio", "Installer", "vswhere.exe");
            if (File.Exists(vswhere) && FindVisualStudio(vswhere) is { } visualStudio)
            {
                yield return visualStudio;
            }
        }
    }

    private static string? FindVisualStudio(string vswhere)
    {
        try
        {
            var startInfo = new ProcessStartInfo(vswhere)
            {
                UseShellExecute = false,
                RedirectStandardOutput = true,
                CreateNoWindow = true
            };
            foreach (var argument in new[] { "-latest", "-prerelease", "-products", "*", "-find", @"Common7\IDE\devenv.exe" })
            {
                startInfo.ArgumentList.Add(argument);
            }

            using var process = Process.Start(startInfo);
            if (process is null)
            {
                return null;
            }

            var output = process.StandardOutput.ReadToEndAsync();
            if (!process.WaitForExit(3000))
            {
                process.Kill(entireProcessTree: true);
                return null;
            }

            return output.GetAwaiter().GetResult().Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries)
                .FirstOrDefault(File.Exists);
        }
        catch (Exception exception) when (exception is Win32Exception or InvalidOperationException or IOException)
        {
            return null;
        }
    }
}
