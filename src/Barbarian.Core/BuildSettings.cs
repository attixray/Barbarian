namespace Barbarian.Core;

public enum BariOperation { Build, Rebuild, Clean, GenerateSolution, Pack }

public enum BariLogging { Normal, Verbose, Quiet }

public enum BariSolutionVariant { Automatic, WithTests, WithoutTests }

public sealed record BuildSettings
{
    public string Product { get; init; } = "";

    public string Goal { get; init; } = "";

    public BariOperation Operation { get; init; }

    public BariLogging Logging { get; init; }

    public bool SoftClean { get; init; }

    public bool KeepReferences { get; init; }

    public bool OpenSolution { get; init; }

    public bool RunTestsAfterBuild { get; init; }

    public BariSolutionVariant SolutionVariant { get; init; }

    public string? StartupOverride { get; init; }

    public string? SolutionOverride { get; init; }

    public BuildSettings AsProfile() => this with { Operation = BariOperation.Build };

    public BuildSettings ForRunMode(BariOperation mode) => IsRunMode(mode)
        ? this with { Operation = mode }
        : throw new ArgumentOutOfRangeException(nameof(mode));

    public bool ProfileEquals(BuildSettings other) =>
        HasSameProfileOptions(other) &&
        RunTestsAfterBuild == other.RunTestsAfterBuild &&
        SoftClean == other.SoftClean &&
        KeepReferences == other.KeepReferences &&
        OpenSolution == other.OpenSolution;

    public bool EffectivelyEquals(BuildSettings other)
    {
        if (Operation != other.Operation || !HasSameProfileOptions(other))
        {
            return false;
        }

        return Operation switch
        {
            BariOperation.Build => RunTestsAfterBuild == other.RunTestsAfterBuild,
            BariOperation.Rebuild or BariOperation.Pack => RunTestsAfterBuild == other.RunTestsAfterBuild &&
                SoftClean == other.SoftClean && KeepReferences == other.KeepReferences,
            BariOperation.Clean => SoftClean == other.SoftClean && KeepReferences == other.KeepReferences,
            BariOperation.GenerateSolution => OpenSolution == other.OpenSolution,
            _ => true
        };
    }

    internal static bool IsRunMode(BariOperation mode) =>
        mode is BariOperation.Build or BariOperation.Rebuild or BariOperation.Pack;

    private bool HasSameProfileOptions(BuildSettings other) =>
        Logging == other.Logging &&
        string.Equals((Product ?? "").Trim(), (other.Product ?? "").Trim(), StringComparison.Ordinal) &&
        string.Equals((Goal ?? "").Trim(), (other.Goal ?? "").Trim(), StringComparison.Ordinal) &&
        SameRelativePath(StartupOverride, other.StartupOverride) &&
        SameRelativePath(SolutionOverride, other.SolutionOverride) &&
        (!string.IsNullOrWhiteSpace(SolutionOverride) || SolutionVariant == other.SolutionVariant);

    private static bool SameRelativePath(string? left, string? right)
    {
        return string.Equals(NormalizeRelativePath(left), NormalizeRelativePath(right), StringComparison.OrdinalIgnoreCase);
    }

    private static string NormalizeRelativePath(string? value)
    {
        var normalized = value?.Trim().Replace('\\', Path.DirectorySeparatorChar)
                                      .Replace('/', Path.DirectorySeparatorChar) ?? "";
        if (normalized.Length == 0 || Path.IsPathRooted(normalized) || normalized.Contains(':'))
        {
            return normalized;
        }

        try
        {
            var reference = AppContext.BaseDirectory;
            return Path.GetRelativePath(reference, Path.GetFullPath(normalized, reference));
        }
        catch (Exception exception) when (exception is ArgumentException or IOException or NotSupportedException)
        {
            return normalized;
        }
    }
}

public sealed record BuildProfile(Guid Id, string Name, BuildSettings Settings);
