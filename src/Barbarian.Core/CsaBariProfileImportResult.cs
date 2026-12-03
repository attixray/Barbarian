namespace Barbarian.Core;

/// <summary>A preview of the saved profiles that can be added to Barbarian.</summary>
public sealed record CsaBariProfileImportResult(
    IReadOnlyList<BuildProfile> Profiles,
    int DuplicateCount,
    IReadOnlyList<CsaBariProfileImportIssue> SkippedProfiles,
    IReadOnlyList<CsaBariProfileImportWarning> Warnings);