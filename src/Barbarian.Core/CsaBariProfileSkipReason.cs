namespace Barbarian.Core;

/// <summary>Why a saved profile could not be imported.</summary>
public enum CsaBariProfileSkipReason
{
    InvalidProfile,
    UnsupportedOperation,
    MultipleProducts,
    DeleteBuildFolders
}