namespace Barbarian.Core;

public enum BuildIssue
{
    None, MissingWorktree, MissingBari, MissingManifest, MissingProduct, MissingGoal, IncompatibleViewerGoal, MissingPackager
}

public static class BuildAvailability
{
    public static BuildIssue Check(SuiteCatalog? catalog, string? worktree, string bariPath, BuildSettings settings)
    {
        if (!Directory.Exists(worktree))
        {
            return BuildIssue.MissingWorktree;
        }

        if (catalog is null || catalog.Error is not null ||
            !string.Equals(catalog.ManifestPath, Path.GetFullPath(Path.Combine(worktree!, "suite.yaml")), StringComparison.OrdinalIgnoreCase))
        {
            return BuildIssue.MissingManifest;
        }

        var product = settings.Product?.Trim();
        var selectedProduct = catalog.Products.FirstOrDefault(entry => entry.Name == product);
        if (settings.Operation != BariOperation.Clean && selectedProduct is null)
        {
            return BuildIssue.MissingProduct;
        }

        var goal = string.IsNullOrWhiteSpace(settings.Goal) ? catalog.DefaultGoal : settings.Goal.Trim();
        if (goal is null || !catalog.Goals.Contains(goal, StringComparer.Ordinal))
        {
            return BuildIssue.MissingGoal;
        }

        if (settings.Operation != BariOperation.Clean && product == "sp-viewer" && !IsViewerGoal(goal))
        {
            return BuildIssue.IncompatibleViewerGoal;
        }

        if (settings.Operation == BariOperation.Pack && selectedProduct?.HasPackager(goal) != true)
        {
            return BuildIssue.MissingPackager;
        }

        return ExternalTools.ResolveBariPath(bariPath) is null ? BuildIssue.MissingBari : BuildIssue.None;
    }

    public static string SuggestGoal(SuiteCatalog? catalog, string? product, string? previousGoal)
    {
        if (catalog is null)
        {
            return previousGoal ?? "";
        }

        var preferred = string.IsNullOrWhiteSpace(previousGoal) ? catalog.DefaultGoal : previousGoal;
        if (product == "sp-viewer")
        {
            var matchingMode = preferred is null || IsViewerGoal(preferred) ? preferred : "viewer-" + preferred;
            var buildMode = preferred?.Split('-').FirstOrDefault(segment => segment is "debug" or "release");
            return catalog.Goals.FirstOrDefault(goal => goal == matchingMode) ??
                   catalog.Goals.FirstOrDefault(goal => IsViewerGoal(goal) && goal.Split('-').Contains(buildMode)) ??
                   catalog.Goals.FirstOrDefault(IsViewerGoal) ??
                   preferred ?? "";
        }

        if (preferred is not null)
        {
            var normalGoal = IsViewerGoal(preferred) ? preferred["viewer-".Length..] : preferred;
            if (catalog.Goals.Contains(normalGoal, StringComparer.Ordinal))
            {
                return normalGoal;
            }
        }

        return catalog.DefaultGoal ?? catalog.Goals.FirstOrDefault() ?? preferred ?? "";
    }

    private static bool IsViewerGoal(string goal) => goal.StartsWith("viewer-", StringComparison.Ordinal);
}
