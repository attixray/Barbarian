using System.Text.RegularExpressions;
using YamlDotNet.RepresentationModel;

namespace Barbarian.Core;

internal sealed partial class PinRepository
{
    private static readonly string[] EngineFiles =
    [
        "3DCore.ini.ok", "CommonDependencies.bat", "Dependencies.bat", "Filter.dll", "Filter.ini.ok",
        "FilterDotnetIf.dll", "Kotem3DC.CLR.dll", "Kotem3DC.COM.dll", "Kotem3DC.dll",
        "Kotem3DC.WindowsForms.dll", "Kotem3DC.Wrapper.dll", "tbb12.dll"
    ];

    private const string BinReposVariable = "$BINREPOS";
    private readonly string architecture;
    private readonly IReadOnlyDictionary<bool, string[]> patterns;

    internal PinRepository(string root, string architecture, YamlMappingNode manifest)
    {
        Root = NormalizeRoot(root);
        this.architecture = architecture;
        var repositoryNode = ManifestDocument.Get(manifest, "fs-repositories");
        patterns = new[] { false, true }.ToDictionary(viewer => viewer, viewer =>
            ReadPatterns(repositoryNode, viewer, architecture, new HashSet<YamlNode>(ReferenceEqualityComparer.Instance)).ToArray());
    }

    internal string Root { get; }

    internal void EnsureAvailable()
    {
        // File.Exists and Directory.Exists suppress access and connection failures.
        using var entries = Directory.EnumerateFileSystemEntries(Root).GetEnumerator();
        entries.MoveNext();
    }

    internal PinIssue? Verify(PinManifest.Family family, string version)
    {
        var familyId = family.State.Family;
        PinIssue? issue;
        try
        {
            issue = familyId == PinFamily.ThreeDCore
                ? VerifyEngine(family, version)
                : VerifyReferencedFiles(family, version);
        }
        catch (Exception exception) when (IsFileError(exception))
        {
            return new PinIssue(familyId, PinIssueKind.RepositoryUnavailable, version, Root, exception.Message);
        }

        if (issue is not null)
        {
            try
            {
                EnsureAvailable();
            }
            catch (Exception exception) when (IsFileError(exception))
            {
                return new PinIssue(familyId, PinIssueKind.RepositoryUnavailable, version, Root, exception.Message);
            }
        }

        return issue;
    }

    internal static bool IsFileError(Exception exception) =>
        exception is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException;

    private PinIssue? VerifyEngine(PinManifest.Family family, string version)
    {
        foreach (var group in family.References.GroupBy(reference => reference.Pack, StringComparer.OrdinalIgnoreCase))
        {
            var packPath = Path.Combine(Root, "x64", group.Key, version);
            var expected = EngineFiles.Concat(group.Any(reference => !reference.Viewer) ? ["CTBridge.dll"] : Array.Empty<string>())
                .ToHashSet(StringComparer.OrdinalIgnoreCase);

            foreach (var reference in group)
            {
                if (!expected.Contains(reference.FileName))
                {
                    return new PinIssue(family.State.Family, PinIssueKind.UnsupportedLayout, version,
                        Path.Combine(packPath, reference.FileName), "This file is outside the published engine pack inventory.");
                }
            }

            foreach (var fileName in expected)
            {
                var filePath = Path.Combine(packPath, fileName);
                if (CheckFile(filePath) is { } problem)
                {
                    return new PinIssue(family.State.Family, PinIssueKind.MissingFile, version, filePath, problem);
                }
            }

            var unexpected = Directory.EnumerateFileSystemEntries(packPath)
                .FirstOrDefault(path => !expected.Contains(Path.GetFileName(path)));
            if (unexpected is not null)
            {
                return new PinIssue(family.State.Family, PinIssueKind.UnexpectedFile, version, unexpected,
                    "The published engine pack must match the release inventory.");
            }
        }

        return null;
    }

    private PinIssue? VerifyReferencedFiles(PinManifest.Family family, string version)
    {
        if (architecture is not ("x64" or "x86"))
        {
            return new PinIssue(family.State.Family, PinIssueKind.UnsupportedLayout, version, Root,
                $"There are no binary repository rules for architecture '{architecture}'.");
        }

        foreach (var reference in family.References.DistinctBy(reference => (reference.Pack, reference.FileName)))
        {
            string? firstPath = null;
            string? firstProblem = null;
            var found = false;
            foreach (var pattern in patterns[reference.Viewer])
            {
                var path = Expand(pattern, reference, version);
                if (path is null)
                {
                    continue;
                }

                var problem = CheckFile(path);
                if (problem is null)
                {
                    found = true;
                    break;
                }

                firstPath ??= path;
                firstProblem ??= problem;
            }

            if (!found)
            {
                return new PinIssue(family.State.Family, PinIssueKind.MissingFile, version, firstPath ?? Root,
                    firstProblem ?? $"No applicable version-bearing fs-repositories pattern for '{reference.Pack}/{reference.FileName}'.");
            }
        }

        return null;
    }

    private string? Expand(string pattern, PinManifest.Reference reference, string version)
    {
        if (!pattern.StartsWith(BinReposVariable, StringComparison.OrdinalIgnoreCase) ||
            pattern.Length <= BinReposVariable.Length || pattern[BinReposVariable.Length] is not ('\\' or '/') ||
            !ContainsPlaceholder(pattern, "VERSION") || !ContainsPlaceholder(pattern, "NAME") ||
            !ContainsPlaceholder(pattern, "FILENAME") || !ContainsPlaceholder(pattern, "EXT"))
        {
            return null;
        }

        var relativePattern = pattern[(BinReposVariable.Length + 1)..];
        if (relativePattern.IndexOf('$') >= 0)
        {
            return null;
        }

        var expanded = PlaceholderPattern().Replace(relativePattern, match => match.Value switch
        {
            "%NAME" => reference.Pack,
            "%FILENAME" => Path.GetFileNameWithoutExtension(reference.FileName),
            "%EXT" => Path.GetExtension(reference.FileName).TrimStart('.'),
            "%VERSION" => version,
            _ => match.Value
        });

        var parts = expanded.Split(['\\', '/']);
        return parts.All(PinManifest.IsLiteralSegment) ? Path.Combine(Root, Path.Combine(parts)) : null;
    }

    private string? CheckFile(string path)
    {
        var relativePath = Path.GetRelativePath(Root, path);
        var parts = relativePath.Split(Path.DirectorySeparatorChar);
        if (Path.IsPathRooted(relativePath) || parts.Any(part => part is "." or ".."))
        {
            return "The file path is outside the configured binary repository.";
        }

        try
        {
            var currentPath = Root;
            foreach (var part in parts)
            {
                currentPath = Path.Combine(currentPath, part);
                if (File.GetAttributes(currentPath).HasFlag(FileAttributes.ReparsePoint))
                {
                    return $"A link in the published file path could redirect outside the repository: '{currentPath}'.";
                }
            }

            return new FileInfo(path).Length > 0 ? null : "The published file is empty.";
        }
        catch (FileNotFoundException)
        {
            return "The published file is missing.";
        }
        catch (DirectoryNotFoundException)
        {
            return "The versioned package directory is missing.";
        }
    }

    private static bool ContainsPlaceholder(string pattern, string placeholder) =>
        PlaceholderPattern().Matches(pattern).Any(match => match.ValueSpan[1..].SequenceEqual(placeholder));

    private static string NormalizeRoot(string root)
    {
        if (OperatingSystem.IsWindows() && root.Length == 2 && char.IsAsciiLetter(root[0]) && root[1] == ':')
        {
            root += Path.DirectorySeparatorChar;
        }

        if (!Path.IsPathFullyQualified(root))
        {
            throw new ArgumentException("The binary repository must be an absolute path.", nameof(root));
        }

        return Path.GetFullPath(root);
    }

    private static IEnumerable<string> ReadPatterns(
        YamlNode? node, bool viewer, string architecture, HashSet<YamlNode> ancestors)
    {
        if (node is null || !ancestors.Add(node))
        {
            yield break;
        }

        switch (node)
        {
            case YamlScalarNode scalar when ManifestDocument.ScalarText(scalar) is { } pattern:
                yield return pattern;
                break;
            case YamlSequenceNode sequence:
                foreach (var child in sequence.Children)
                {
                    foreach (var pattern in ReadPatterns(child, viewer, architecture, ancestors))
                    {
                        yield return pattern;
                    }
                }
                break;
            case YamlMappingNode mapping:
                foreach (var entry in mapping.Children)
                {
                    if (entry.Key is not YamlScalarNode { Value: string key } || !Applies(key, viewer, architecture))
                    {
                        continue;
                    }

                    foreach (var pattern in ReadPatterns(entry.Value, viewer, architecture, ancestors))
                    {
                        yield return pattern;
                    }
                }
                break;
        }

        ancestors.Remove(node);
    }

    private static bool Applies(string key, bool viewer, string architecture) => key switch
    {
        "when viewer" => viewer,
        "when not viewer" => !viewer,
        "when x64" or "when not x86" => architecture == "x64",
        "when x86" or "when not x64" => architecture == "x86",
        _ => false
    };

    [GeneratedRegex(@"%[A-Z]+", RegexOptions.CultureInvariant)]
    private static partial Regex PlaceholderPattern();
}
