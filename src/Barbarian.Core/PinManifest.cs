using System.Text;
using System.Text.RegularExpressions;
using YamlDotNet.RepresentationModel;

namespace Barbarian.Core;

internal sealed partial class PinManifest
{
    internal sealed record Reference(string Pack, bool Viewer, string FileName, string Version, int Offset);

    internal sealed record Family(PinFamilyState State, IReadOnlyList<Reference> References);

    private sealed record Requirement(string Alias, string Pack, bool Viewer, params string[] Files);

    private static readonly IReadOnlyDictionary<PinFamily, Requirement[]> requirements =
        new Dictionary<PinFamily, Requirement[]>
        {
            [PinFamily.ThreeDCore] =
            [
                new("3dcore", "3DCore.SPRESV", true, "Kotem3DC.CLR.dll", "Kotem3DC.dll", "tbb12.dll"),
                new("3dcore", "3DCore.FULL", false, "Kotem3DC.CLR.dll", "Kotem3DC.dll", "tbb12.dll", "CTBridge.dll"),
                new("3dcore-com", "3DCore.SPRESV", true, "Kotem3DC.Wrapper.dll", "Kotem3DC.COM.dll"),
                new("3dcore-com", "3DCore.FULL", false, "Kotem3DC.Wrapper.dll", "Kotem3DC.COM.dll"),
                new("filter", "3DCore.SPRESV", true, "FilterDotnetIf.dll", "Filter.dll"),
                new("filter", "3DCore.FULL", false, "FilterDotnetIf.dll", "Filter.dll")
            ],
            [PinFamily.MathLib] =
            [
                new("mathlibCommon", "MathLib.SPRESV_w_LIC", true, "BESTFIT.DLL", "SFLOAD.DLL"),
                new("mathlibCommon", "MathLib.FULL", false, "BESTFIT.DLL", "SFLOAD.DLL", "SFUSER.DLL"),
                new("mathlib", "MathLib.SPRESV_w_LIC", true, "SFSURF.DLL"),
                new("mathlib", "MathLib.FULL", false, "SFSURF.DLL")
            ],
            [PinFamily.GDnTlib] =
            [
                new("gdntlib", "gdntlib-spresv", true, "kotemgdt.dll"),
                new("gdntlib", "gdntlib", false, "kotemgdt.dll", "kotemgdt.xml")
            ]
        };

    internal PinManifest(ManifestDocument document)
    {
        Document = document;
        var aliases = ManifestDocument.Get(document.Root, "aliases") as YamlMappingNode;
        Families = requirements.Select(pair => ReadFamily(pair.Key, pair.Value, aliases, document.Text)).ToArray();
    }

    internal ManifestDocument Document { get; }

    internal IReadOnlyList<Family> Families { get; }

    internal byte[] Patch(IReadOnlyDictionary<PinFamily, string> changes)
    {
        var text = new StringBuilder(Document.Text);
        var replacements = Families.Where(family => changes.ContainsKey(family.State.Family))
            .SelectMany(family => family.References.Select(reference => (reference, changes[family.State.Family])))
            .OrderByDescending(replacement => replacement.reference.Offset);
        foreach (var (reference, version) in replacements)
        {
            text.Remove(reference.Offset, reference.Version.Length).Insert(reference.Offset, version);
        }

        return Document.Encode(text.ToString());
    }

    internal static bool IsLiteralSegment(string value) =>
        SegmentPattern().IsMatch(value) &&
        value is not "." and not ".." &&
        !value.EndsWith('.') &&
        !ReservedNamePattern().IsMatch(value);

    private static Family ReadFamily(
        PinFamily family, Requirement[] required, YamlMappingNode? aliases, string text)
    {
        var references = new List<Reference>();
        var errors = new List<string>();
        var packs = required.Select(item => item.Pack).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var alias in required.GroupBy(item => item.Alias, StringComparer.Ordinal))
        {
            var node = aliases is null ? null : ManifestDocument.Get(aliases, alias.Key);
            var expected = alias.ToDictionary(item => item.Pack, StringComparer.OrdinalIgnoreCase);
            var candidates = new List<Reference>();
            var anchored = aliases is not null && !aliases.Anchor.IsEmpty;
            foreach (var (scalar, hasAnchor) in ReadUris(node, anchored, new HashSet<YamlNode>(ReferenceEqualityComparer.Instance)))
            {
                const string Scheme = "fsrepo://";
                if (scalar.Value is not { } uri || !uri.StartsWith(Scheme, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                var parts = uri[Scheme.Length..].Split('/');
                var pack = parts[0];
                if (!packs.Contains(pack))
                {
                    continue;
                }

                if (parts.Length != 3 || !IsLiteralSegment(parts[1]) || !IsLiteralSegment(parts[2]))
                {
                    errors.Add($"The alias '{alias.Key}' has an invalid versioned URI for '{pack}'.");
                    continue;
                }

                if (!expected.TryGetValue(pack, out var requirement))
                {
                    errors.Add($"The alias '{alias.Key}' unexpectedly references the package '{pack}'.");
                    continue;
                }

                var offset = GetVersionOffset(text, scalar, uri, Scheme.Length + pack.Length + 1);
                if (hasAnchor || offset < 0)
                {
                    errors.Add($"The alias '{alias.Key}' uses an anchored or nonliteral URI for '{pack}/{parts[2]}'.");
                }

                candidates.Add(new Reference(pack, requirement.Viewer, parts[2], parts[1], offset));
            }

            foreach (var requirement in alias)
            {
                foreach (var fileName in requirement.Files)
                {
                    if (!candidates.Any(reference => string.Equals(reference.Pack, requirement.Pack, StringComparison.OrdinalIgnoreCase) &&
                                                     string.Equals(reference.FileName, fileName, StringComparison.OrdinalIgnoreCase)))
                    {
                        errors.Add($"The alias '{alias.Key}' is missing '{requirement.Pack}/{fileName}'.");
                    }
                }
            }

            references.AddRange(candidates);
        }

        var variants = references.Select(reference => new PinVariant(reference.Pack, reference.Version))
            .Distinct()
            .ToArray();
        var versions = variants.Select(variant => variant.Version).Distinct(StringComparer.Ordinal).ToArray();
        if (references.GroupBy(reference => reference.Offset).Any(group => group.Count() > 1))
        {
            errors.Add("Multiple references share one YAML scalar.");
        }

        var state = new PinFamilyState(family, versions.Length == 1 ? versions[0] : null, versions.Length > 1,
            variants, errors.Count == 0 ? null : string.Join(Environment.NewLine, errors.Distinct()));
        return new Family(state, references);
    }

    private static IEnumerable<(YamlScalarNode Scalar, bool Anchored)> ReadUris(
        YamlNode? node, bool anchored, HashSet<YamlNode> ancestors)
    {
        if (node is null || !ancestors.Add(node))
        {
            yield break;
        }

        var hasAnchor = anchored || !node.Anchor.IsEmpty;
        switch (node)
        {
            case YamlScalarNode scalar:
                yield return (scalar, hasAnchor);
                break;
            case YamlSequenceNode sequence:
                foreach (var child in sequence.Children)
                {
                    foreach (var uri in ReadUris(child, hasAnchor, ancestors))
                    {
                        yield return uri;
                    }
                }
                break;
            case YamlMappingNode mapping:
                if (ManifestDocument.Get(mapping, "uri") is YamlScalarNode uriScalar)
                {
                    yield return (uriScalar, hasAnchor || !uriScalar.Anchor.IsEmpty);
                }

                foreach (var entry in mapping.Children)
                {
                    if (entry.Key is not YamlScalarNode { Value: string key } || !key.StartsWith("when ", StringComparison.Ordinal))
                    {
                        continue;
                    }

                    foreach (var uri in ReadUris(entry.Value, hasAnchor, ancestors))
                    {
                        yield return uri;
                    }
                }
                break;
        }

        ancestors.Remove(node);
    }

    private static int GetVersionOffset(string text, YamlScalarNode scalar, string uri, int relativeOffset)
    {
        if (scalar.Start.Index < 0 || scalar.End.Index > text.Length || scalar.End.Index <= scalar.Start.Index)
        {
            return -1;
        }

        var start = (int)scalar.Start.Index;
        var length = (int)(scalar.End.Index - scalar.Start.Index);
        var source = text.AsSpan(start, length);
        if (source.SequenceEqual(uri))
        {
            return start + relativeOffset;
        }

        if (source.Length == uri.Length + 2 && source[0] is '\'' or '"' && source[^1] == source[0] &&
            source[1..^1].SequenceEqual(uri))
        {
            return start + relativeOffset + 1;
        }

        return -1;
    }

    [GeneratedRegex(@"^[0-9A-Za-z._+-]{1,255}\z", RegexOptions.CultureInvariant)]
    private static partial Regex SegmentPattern();

    [GeneratedRegex(@"^(?:CON|PRN|AUX|NUL|COM[1-9]|LPT[1-9])(?:\.|\z)", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase)]
    private static partial Regex ReservedNamePattern();
}
