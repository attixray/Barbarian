namespace Barbarian.Core;

public enum PinFamily
{
    ThreeDCore,
    MathLib,
    GDnTlib
}

public enum PinIssueKind
{
    ManifestUnavailable,
    UnsupportedLayout,
    MixedVersions,
    InvalidVersion,
    RepositoryUnavailable,
    MissingFile,
    UnexpectedFile,
    ManifestChanged,
    WriteFailed
}

public sealed record PinVariant(string Pack, string Version);

public sealed record PinFamilyState(
    PinFamily Family, string? Version, bool IsMixed, IReadOnlyList<PinVariant> Variants, string? Error);

public sealed class PinSnapshot
{
    internal PinSnapshot(string manifestPath, PinManifest? manifest, string? error)
    {
        ManifestPath = manifestPath;
        Manifest = manifest;
        Error = error;
        Families = manifest?.Families.Select(family => family.State).ToArray()
            ?? Enum.GetValues<PinFamily>().Select(family => new PinFamilyState(family, null, false, [], error)).ToArray();
    }

    public string ManifestPath { get; }
    public string? Error { get; }
    public IReadOnlyList<PinFamilyState> Families { get; }
    internal PinManifest? Manifest { get; }
}

public sealed record PinIssue(PinFamily? Family, PinIssueKind Kind, string? Version, string? Path, string? Detail);

public sealed record PinApplyResult(bool Success, bool Changed, IReadOnlyList<PinIssue> Issues);
