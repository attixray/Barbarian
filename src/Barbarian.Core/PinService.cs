namespace Barbarian.Core;

public sealed class PinService
{
    public PinSnapshot Read(string worktreeRoot)
    {
        var path = Path.Combine(worktreeRoot, "suite.yaml");
        try
        {
            path = ManifestDocument.GetPath(worktreeRoot);
            return new PinSnapshot(path, new PinManifest(ManifestDocument.Read(path)), null);
        }
        catch (Exception exception) when (ManifestDocument.IsReadError(exception))
        {
            return new PinSnapshot(path, null, exception.Message);
        }
    }

    public PinApplyResult Apply(PinSnapshot snapshot, IReadOnlyDictionary<PinFamily, string> changes,
        string? binReposRoot = null, string architecture = "x64")
    {
        if (changes.Count == 0)
        {
            return new PinApplyResult(true, false, []);
        }

        if (snapshot.Manifest is not { } manifest)
        {
            return Failure(new PinIssue(null, PinIssueKind.ManifestUnavailable, null, snapshot.ManifestPath, snapshot.Error));
        }

        var requested = changes.Where(change =>
                !manifest.Families.Any(family => family.State.Family == change.Key &&
                                                family.State.Version == change.Value))
            .ToDictionary();
        if (requested.Count == 0)
        {
            return new PinApplyResult(true, false, []);
        }

        var issues = new List<PinIssue>();
        var candidates = new List<(PinManifest.Family Family, string Version)>();
        foreach (var (familyId, version) in requested)
        {
            var family = manifest.Families.SingleOrDefault(family => family.State.Family == familyId);
            if (family is null || family.State.Error is { })
            {
                issues.Add(new PinIssue(familyId, PinIssueKind.UnsupportedLayout, version, snapshot.ManifestPath,
                    family?.State.Error));
            }
            else if (family.State.IsMixed)
            {
                var values = string.Join(Environment.NewLine, family.State.Variants.Select(variant =>
                    $"{variant.Pack}: {variant.Version}"));
                issues.Add(new PinIssue(familyId, PinIssueKind.MixedVersions, version, snapshot.ManifestPath, values));
            }
            else if (!PinManifest.IsLiteralSegment(version))
            {
                issues.Add(new PinIssue(familyId, PinIssueKind.InvalidVersion, version, null, null));
            }
            else
            {
                candidates.Add((family, version));
            }
        }

        if (candidates.Count != 0)
        {
            ValidatePackages(manifest, candidates, binReposRoot, architecture, issues);
        }

        if (issues.Count != 0)
        {
            return new PinApplyResult(false, false, issues.ToArray());
        }

        return ReplaceManifest(manifest.Document, manifest.Patch(requested));
    }

    private static void ValidatePackages(PinManifest manifest,
        List<(PinManifest.Family Family, string Version)> candidates, string? binReposRoot, string architecture,
        List<PinIssue> issues)
    {
        var root = string.IsNullOrWhiteSpace(binReposRoot) ? Environment.GetEnvironmentVariable("BINREPOS") : binReposRoot;
        PinRepository repository;
        try
        {
            if (string.IsNullOrWhiteSpace(root))
            {
                throw new IOException("BINREPOS is unset.");
            }

            repository = new PinRepository(root, architecture, manifest.Document.Root);
            repository.EnsureAvailable();
        }
        catch (Exception exception) when (PinRepository.IsFileError(exception))
        {
            issues.AddRange(candidates.Select(candidate => new PinIssue(candidate.Family.State.Family,
                PinIssueKind.RepositoryUnavailable, candidate.Version, root, exception.Message)));
            return;
        }

        foreach (var (family, version) in candidates)
        {
            if (repository.Verify(family, version) is { } issue)
            {
                issues.Add(issue);
            }
        }
    }

    private static PinApplyResult ReplaceManifest(ManifestDocument document, byte[] replacement)
    {
        var path = document.Path;
        var directory = Path.GetDirectoryName(path)!;
        var stagePath = Path.Combine(directory, $".barbarian-suite-{Guid.NewGuid():N}.tmp");
        try
        {
            using var transactionLock = AcquireLock(Path.Combine(directory, ".barbarian-suite.lock"));
            using (var stage = new FileStream(stagePath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                stage.Write(replacement);
                stage.Flush(flushToDisk: true);
            }

            // Windows must be able to close all open handles to the destination for an atomic overwrite.
            // Keep the checkout writer lock across the final byte check and same-directory rename.
            var actual = File.ReadAllBytes(path);
            if (!actual.AsSpan().SequenceEqual(document.Bytes))
            {
                return Conflict(path);
            }

            File.Move(stagePath, path, overwrite: true);
            return new PinApplyResult(true, true, []);
        }
        catch (FileNotFoundException exception) when (exception.FileName == path)
        {
            return Conflict(path);
        }
        catch (Exception exception) when (PinRepository.IsFileError(exception))
        {
            return Failure(new PinIssue(null, PinIssueKind.WriteFailed, null, path, exception.Message));
        }
        finally
        {
            try
            {
                File.Delete(stagePath);
            }
            catch (Exception exception) when (PinRepository.IsFileError(exception))
            {
                // A failed cleanup does not change the result of the manifest transaction.
            }
        }
    }

    private static FileStream AcquireLock(string lockPath)
    {
        var deadline = Environment.TickCount64 + 5000;
        while (true)
        {
            try
            {
                return new FileStream(lockPath, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None,
                    bufferSize: 1, FileOptions.DeleteOnClose);
            }
            catch (IOException exception) when ((exception.HResult & 0xFFFF) is 11 or 32 or 33 &&
                                                Environment.TickCount64 < deadline)
            {
                Thread.Sleep(20);
            }
        }
    }

    private static PinApplyResult Conflict(string path) =>
        Failure(new PinIssue(null, PinIssueKind.ManifestChanged, null, path, null));

    private static PinApplyResult Failure(PinIssue issue) => new(false, false, [issue]);
}
