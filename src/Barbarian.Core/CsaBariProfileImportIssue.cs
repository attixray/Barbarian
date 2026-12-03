namespace Barbarian.Core;

/// <summary>A saved profile that cannot be represented safely in Barbarian.</summary>
public sealed record CsaBariProfileImportIssue(
    string ProfileName,
    CsaBariProfileSkipReason Reason,
    string? BuildMode = null);