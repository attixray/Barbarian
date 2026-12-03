using Barbarian.Core;

namespace Barbarian.Tests;

public sealed class CatalogTests : IDisposable
{
    private readonly string root = Directory.CreateTempSubdirectory("barbarian-catalog-").FullName;

    [Fact]
    public void ReadsTextVersionNamedGoalsAndScalarOrSequenceStartups()
    {
        WriteManifest("""
            aliases:
              version: 99.0.0.9
            version: '014.0.0.012-preview.2+local'
            default-goal: debug-x64
            goals:
              - name: debug-x64
              - name: viewer-release-x64
                incorporates: [release-x64, viewer]
            products:
              - name: Sp-Test
                startup: Shell.Main
              - name: viewer-tools
                startup:
                  - Viewer.UI
                  - Viewer.Console
                  - when demo:
                      - Demo
              - name: payload
              - when demo:
                  - name: hidden
            """);

        var catalog = SuiteCatalog.Load(root);

        Assert.Null(catalog.Error);
        Assert.Null(catalog.VersionError);
        Assert.Equal("014.0.0.012-preview.2+local", catalog.Version);
        Assert.Equal(Path.Combine(root, "suite.yaml"), catalog.ManifestPath);
        Assert.Equal(["debug-x64", "viewer-release-x64"], catalog.Goals);
        Assert.Equal("debug-x64", catalog.DefaultGoal);
        Assert.Collection(catalog.Products,
            product =>
            {
                Assert.Equal("Sp-Test", product.Name);
                Assert.Equal(["Shell.Main"], product.Startups);
            },
            product => Assert.Equal(["Viewer.UI", "Viewer.Console"], product.Startups),
            product => Assert.Empty(product.Startups));
    }

    [Theory]
    [InlineData("")]
    [InlineData("version: [14, 0]")]
    [InlineData("version: null")]
    [InlineData("version: invalid text")]
    public void MissingOrMalformedVersionLeavesCatalogAvailable(string version)
    {
        WriteManifest(version + "\nproducts: [{name: demo, startup: Demo}]\n");

        var catalog = SuiteCatalog.Load(root);

        Assert.Null(catalog.Version);
        Assert.NotNull(catalog.VersionError);
        Assert.Null(catalog.Error);
        Assert.Single(catalog.Products);
    }

    [Fact]
    public void ReloadClearsVersionAfterManifestDisappears()
    {
        WriteManifest("version: 14.0.0.12");
        Assert.Equal("14.0.0.12", SuiteCatalog.Load(root).Version);
        File.Delete(Path.Combine(root, "suite.yaml"));

        var catalog = SuiteCatalog.Load(root);

        Assert.Null(catalog.Version);
        Assert.NotNull(catalog.VersionError);
        Assert.NotNull(catalog.Error);
    }

    [Theory]
    [InlineData(BariOperation.Pack, " ready ", "", BuildIssue.None)]
    [InlineData(BariOperation.Pack, "no-packager", "release-x64", BuildIssue.MissingPackager)]
    [InlineData(BariOperation.Pack, "scalar-packager", "release-x64", BuildIssue.MissingPackager)]
    [InlineData(BariOperation.Pack, "missing-type", "release-x64", BuildIssue.MissingPackager)]
    [InlineData(BariOperation.Pack, "nested-packager", "release-x64", BuildIssue.MissingPackager)]
    [InlineData(BariOperation.Pack, "unknown", "release-x64", BuildIssue.MissingProduct)]
    [InlineData(BariOperation.Pack, "ready", "unknown", BuildIssue.MissingGoal)]
    [InlineData(BariOperation.Build, "no-packager", "release-x64", BuildIssue.None)]
    public void PackAvailabilityRequiresAPackagerOnTheSelectedProduct(
        BariOperation operation, string product, string goal, BuildIssue expected)
    {
        WriteManifest("""
            default-goal: debug-x64
            goals:
              - debug-x64
              - release-x64
            products:
              - name: ready
                packager:
                  type: nuget
                  param: {id: Ready}
              - name: no-packager
                postprocessors: [nuget]
              - name: scalar-packager
                packager: nuget
              - name: missing-type
                packager: {param: {id: MissingType}}
              - name: nested-packager
                when release-x64:
                  packager: {type: nuget}
            """);
        var bariPath = Path.Combine(root, "bari.exe");
        File.WriteAllText(bariPath, "");
        var settings = new BuildSettings { Operation = operation, Product = product, Goal = goal };

        var issue = BuildAvailability.Check(SuiteCatalog.Load(root), root, bariPath, settings);

        Assert.Equal(expected, issue);
    }

    [Theory]
    [InlineData("release", true, true)]
    [InlineData("release-x64", true, true)]
    [InlineData("debug-x64", false, true)]
    [InlineData("viewer-release-x64", true, false)]
    [InlineData("release-x86", false, true)]
    public void PackagerTypesCanDependOnIncorporatedAndNegatedGoals(
        string goal, bool hasReleasePackager, bool hasNonViewerPackager)
    {
        WriteManifest("""
            goals:
              - name: release
                incorporates: [Optimized, x64]
              - name: release-x64
                incorporates: [release]
              - name: debug-x64
                incorporates: [debug, x64]
              - name: viewer-release-x64
                incorporates: [viewer, release-x64]
              - name: release-x86
                incorporates: [optimized, x86]
            products:
              - name: release-package
                packager:
                  when optimized:
                    when x64:
                      type: nuget
              - name: non-viewer-package
                packager:
                  when not viewer:
                    type: inno
            """);

        var catalog = SuiteCatalog.Load(root);

        Assert.Equal(hasReleasePackager, catalog.Products[0].HasPackager(goal));
        Assert.Equal(hasNonViewerPackager, catalog.Products[1].HasPackager(goal));
    }

    [Theory]
    [InlineData("", "debug")]
    [InlineData("goals: []", "debug")]
    [InlineData("default-goal: release", "release")]
    public void OmittingGoalsUsesBarisBuiltInGoals(string rootSettings, string expectedDefault)
    {
        WriteManifest(rootSettings + "\n" + """
            products:
              - name: ready
                packager:
                  when debug: {type: nuget}
                  when release: {type: nuget}
            """);
        var bariPath = Path.Combine(root, "bari.exe");
        File.WriteAllText(bariPath, "");
        var settings = new BuildSettings { Operation = BariOperation.Pack, Product = "ready" };

        var catalog = SuiteCatalog.Load(root);

        Assert.Equal(["debug", "release"], catalog.Goals);
        Assert.Equal(expectedDefault, catalog.DefaultGoal);
        Assert.Equal(BuildIssue.None, BuildAvailability.Check(catalog, root, bariPath, settings));
        Assert.Equal(BuildIssue.None, BuildAvailability.Check(catalog, root, bariPath, settings with { Goal = "release" }));
    }

    [Fact]
    public void ExplicitlyMalformedGoalsRemainUnavailable()
    {
        WriteManifest("goals: invalid");

        var catalog = SuiteCatalog.Load(root);

        Assert.Empty(catalog.Goals);
        Assert.Null(catalog.DefaultGoal);
    }

    [Fact]
    public void RecursivePackagerConditionMakesTheActiveGoalUnavailable()
    {
        WriteManifest("""
            products:
              - name: cyclic
                packager: &recipe
                  when debug: *recipe
                  type: nuget
            """);

        var catalog = SuiteCatalog.Load(root);
        var product = Assert.Single(catalog.Products);

        Assert.False(product.HasPackager("debug"));
        Assert.True(product.HasPackager("release"));
    }

    public void Dispose() => Directory.Delete(root, recursive: true);

    private void WriteManifest(string content) => File.WriteAllText(Path.Combine(root, "suite.yaml"), content);
}
