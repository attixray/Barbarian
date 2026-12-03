namespace Barbarian.Core;

/// <summary>An additional action that Barbarian omits from an imported profile.</summary>
public sealed record CsaBariProfileImportWarning(string ProfileName, CsaBariProfileWarningReason Reason);