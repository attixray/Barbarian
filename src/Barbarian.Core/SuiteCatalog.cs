using System.Text.RegularExpressions;
using YamlDotNet.RepresentationModel;

namespace Barbarian.Core;

public sealed record SuiteProduct(string Name, IReadOnlyList<string> Startups)
{
    internal IReadOnlyList<string> PackagerGoals { get; init; } = [];

    public bool HasPackager(string goal) => PackagerGoals.Contains(goal, StringComparer.Ordinal);
}

public sealed partial record SuiteCatalog(
    string ManifestPath,
    string? Version,
    string? VersionError,
    string? Error,
    IReadOnlyList<string> Goals,
    string? DefaultGoal,
    IReadOnlyList<SuiteProduct> Products)
{
    public static SuiteCatalog Load(string worktreeRoot)
    {
        var path = Path.Combine(worktreeRoot, "suite.yaml");
        try
        {
            path = ManifestDocument.GetPath(worktreeRoot);
            var document = ManifestDocument.Read(path);
            var root = document.Root;
            var versionNode = ManifestDocument.Get(root, "version");
            var version = ManifestDocument.ScalarText(versionNode);
            var versionError = versionNode is null
                ? "The root version key is missing."
                : version is null || !VersionPattern().IsMatch(version)
                    ? "The root version key must contain a version scalar."
                    : null;

            var goalEntries = ManifestDocument.Get(root, "goals");
            var implicitGoals = goalEntries is null or YamlSequenceNode { Children.Count: 0 };
            var goalConditions = ReadGoalConditions(goalEntries, implicitGoals);
            var defaultGoal = ManifestDocument.ScalarText(ManifestDocument.Get(root, "default-goal"));
            return new SuiteCatalog(
                path,
                versionError is null ? version : null,
                versionError,
                null,
                goalConditions.Keys.ToArray(),
                defaultGoal ?? (implicitGoals ? "debug" : null),
                ReadEntries(root, "products")
                    .Select(entry => new SuiteProduct(entry.Name, ReadStartups(entry.Mapping))
                    {
                        PackagerGoals = ReadPackagerGoals(entry.Mapping, goalConditions)
                    })
                    .ToArray());
        }
        catch (Exception exception) when (ManifestDocument.IsReadError(exception))
        {
            return new SuiteCatalog(path, null, exception.Message, exception.Message, [], null, []);
        }
    }

    private static IEnumerable<(string Name, YamlMappingNode Mapping)> ReadEntries(YamlMappingNode root, string key)
    {
        if (ManifestDocument.Get(root, key) is not YamlSequenceNode entries)
        {
            yield break;
        }

        var names = new HashSet<string>(StringComparer.Ordinal);
        foreach (var node in entries.Children)
        {
            if (node is YamlMappingNode mapping &&
                ManifestDocument.ScalarText(ManifestDocument.Get(mapping, "name")) is { } name &&
                names.Add(name))
            {
                yield return (name, mapping);
            }
        }
    }

    private static Dictionary<string, HashSet<string>> ReadGoalConditions(YamlNode? goalEntries, bool implicitGoals)
    {
        var goals = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
        IEnumerable<(string Name, YamlMappingNode? Mapping)> entries = implicitGoals
            ? [("debug", null), ("release", null)]
            : ReadGoalEntries(goalEntries);
        foreach (var (name, mapping) in entries)
        {
            var conditions = new HashSet<string>(StringComparer.InvariantCultureIgnoreCase) { name };
            if (mapping is not null)
            {
                foreach (var (incorporated, _) in ReadGoalEntries(ManifestDocument.Get(mapping, "incorporates")))
                {
                    if (goals.TryGetValue(incorporated, out var inherited))
                    {
                        conditions.UnionWith(inherited);
                    }
                    else
                    {
                        conditions.Add(incorporated);
                    }
                }
            }

            goals.TryAdd(name, conditions);
        }

        return goals;
    }

    private static IEnumerable<(string Name, YamlMappingNode? Mapping)> ReadGoalEntries(YamlNode? node)
    {
        if (node is not YamlSequenceNode entries)
        {
            yield break;
        }

        foreach (var entry in entries.Children)
        {
            var mapping = entry as YamlMappingNode;
            var name = ManifestDocument.ScalarText(mapping is null ? entry : ManifestDocument.Get(mapping, "name"));
            if (name is not null)
            {
                yield return (name, mapping);
            }
        }
    }

    private static IReadOnlyList<string> ReadPackagerGoals(YamlMappingNode product,
        IReadOnlyDictionary<string, HashSet<string>> goalConditions)
    {
        // Bari reads the packager mapping directly and applies goal conditions to its type.
        if (ManifestDocument.Get(product, "packager") is not YamlMappingNode packager)
        {
            return [];
        }

        return goalConditions
            .Where(goal => ManifestDocument.ScalarText(ReadPackagerType(packager, goal.Value,
                new(ReferenceEqualityComparer.Instance)).Type) is not null)
            .Select(goal => goal.Key)
            .ToArray();
    }

    private static (YamlNode? Type, bool Stop) ReadPackagerType(YamlMappingNode packager,
        IReadOnlySet<string> conditions, HashSet<YamlMappingNode> ancestors)
    {
        if (!ancestors.Add(packager))
        {
            return (null, true);
        }

        foreach (var (key, value) in packager.Children)
        {
            if (ManifestDocument.ScalarText(key) is not { } name)
            {
                continue;
            }

            if (name == "type")
            {
                return (value, true);
            }

            if (name.StartsWith("when ", StringComparison.Ordinal) && value is YamlMappingNode conditional)
            {
                var condition = name["when ".Length..];
                var negated = condition.StartsWith("not ", StringComparison.Ordinal);
                if (negated)
                {
                    condition = condition["not ".Length..];
                }

                if (conditions.Contains(condition) != negated &&
                    ReadPackagerType(conditional, conditions, ancestors) is { Stop: true } result)
                {
                    return result;
                }
            }
        }

        ancestors.Remove(packager);
        return (null, false);
    }

    private static IReadOnlyList<string> ReadStartups(YamlMappingNode product)
    {
        var startup = ManifestDocument.Get(product, "startup");
        if (startup is YamlSequenceNode sequence)
        {
            return sequence.Children.Select(ManifestDocument.ScalarText)
                .OfType<string>()
                .Distinct(StringComparer.Ordinal)
                .ToArray();
        }

        return ManifestDocument.ScalarText(startup) is { } name ? [name] : [];
    }

    [GeneratedRegex(@"^[0-9]+(?:\.[0-9]+)*(?:[-+][0-9A-Za-z][0-9A-Za-z._+-]*)?\z", RegexOptions.CultureInvariant)]
    private static partial Regex VersionPattern();
}
