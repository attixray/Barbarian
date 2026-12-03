using Barbarian.Core;

namespace Barbarian.Tests;

public sealed class WorktreeMaintenanceTests : IDisposable
{
    private readonly string root = Path.Combine(Path.GetTempPath(), "barbarian-maint-" + Guid.NewGuid().ToString("N"));

    public WorktreeMaintenanceTests()
    {
        Directory.CreateDirectory(root);
        File.WriteAllText(Path.Combine(root, "suite.yaml"), "version: 1.0");
        foreach (var leaf in new[] { "cache", "target" })
        {
            var nested = Directory.CreateDirectory(Path.Combine(root, leaf, "nested"));
            File.WriteAllText(Path.Combine(nested.FullName, "data.txt"), leaf);
        }
    }

    [Theory]
    [InlineData(WorktreeFolder.Cache, "cache", "target")]
    [InlineData(WorktreeFolder.Target, "target", "cache")]
    public async Task ClearRemovesOnlySelectedTreeAndCanBeRepeated(WorktreeFolder folder, string cleared, string kept)
    {
        var runner = new BuildRunner();
        await WorktreeMaintenance.ClearAsync(root, folder, runner);
        await WorktreeMaintenance.ClearAsync(root, folder, runner);
        Assert.False(Directory.Exists(Path.Combine(root, cleared)));
        Assert.Equal(kept, File.ReadAllText(Path.Combine(root, kept, "nested", "data.txt")));
        Assert.True(File.Exists(Path.Combine(root, "suite.yaml")));
    }

    [Fact]
    public async Task MissingManifestRetainsOutput()
    {
        File.Delete(Path.Combine(root, "suite.yaml"));
        await Assert.ThrowsAsync<IOException>(() => WorktreeMaintenance.ClearAsync(root, WorktreeFolder.Target, new BuildRunner()));
        Assert.True(File.Exists(Path.Combine(root, "target", "nested", "data.txt")));
    }

    [Fact]
    public void RefusesRelativeRootAndUnknownFolder()
    {
        Assert.Throws<ArgumentException>(() => WorktreeMaintenance.GetDirectory(".", WorktreeFolder.Cache));
        Assert.Throws<ArgumentOutOfRangeException>(() => WorktreeMaintenance.GetDirectory(root, (WorktreeFolder)33));
    }

    public void Dispose() => Directory.Delete(root, true);
}
