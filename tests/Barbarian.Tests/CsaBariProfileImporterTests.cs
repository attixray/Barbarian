using Barbarian.Core;
using System.Xml;

namespace Barbarian.Tests;

public sealed class CsaBariProfileImporterTests : IDisposable
{
    private readonly string root = Directory.CreateTempSubdirectory("barbarian-csabari-").FullName;

    [Fact]
    public void ReadsSavedPresetFieldsAndReportsOmittedFollowUpActions()
    {
        var path = WriteSettings("""
            <Settings>
              <Repositories><string>legacy-repository</string></Repositories>
              <Presets>
                <my_preset>
                  <Name>Build &amp; review</Name>
                  <DescriptionDoesNotExist/>
                </my_preset>
                <Nightly_x0020_Profile>
                  <Name>Nightly build</Name>
                  <Repository>legacy-repository</Repository>
                  <ImagePath>legacy-image.png</ImagePath>
                  <Output>legacy-output</Output>
                  <Products><string>demo</string></Products>
                  <BuildMode>RebuildRelease</BuildMode>
                  <Goal>-</Goal>
                  <SoftClean>true</SoftClean>
                  <Verbose>true</Verbose>
                  <LoadFolder>true</LoadFolder>
                  <LoadSolution>true</LoadSolution>
                </Nightly_x0020_Profile>
              </Presets>
            </Settings>
            """);
        var source = File.ReadAllText(path);

        var result = CsaBariProfileImporter.Import(path, []);

        var profile = Assert.Single(result.Profiles);
        Assert.Equal("Nightly build", profile.Name);
        Assert.Equal("demo", profile.Settings.Product);
        Assert.Equal("release-x64", profile.Settings.Goal);
        Assert.Equal(Guid.Parse("e8d3debd-3c40-b3fe-07f8-90edd656fe1e"), profile.Id);
        Assert.Equal(BariOperation.Build, profile.Settings.Operation);
        Assert.Equal(BariLogging.Verbose, profile.Settings.Logging);
        Assert.True(profile.Settings.SoftClean);
        Assert.False(profile.Settings.OpenSolution);
        Assert.False(profile.Settings.RunTestsAfterBuild);
        Assert.Equal(
            [
                new(profile.Name, CsaBariProfileWarningReason.OutputCopy),
                new(profile.Name, CsaBariProfileWarningReason.OpenFolder),
                new(profile.Name, CsaBariProfileWarningReason.OpenSolution)
            ],
            result.Warnings);
        Assert.Equal(CsaBariProfileSkipReason.InvalidProfile, Assert.Single(result.SkippedProfiles).Reason);
        Assert.Equal(source, File.ReadAllText(path));
    }

    [Theory]
    [InlineData("BuildDebug", "demo", "-", true, "debug-x86", false, false)]
    [InlineData("BuildRelease", "sp-viewer", "-", false, "viewer-release-x64", false, false)]
    [InlineData("RebuildDebug", "spcAll", "-", false, "spc-all-debug-x64", true, false)]
    [InlineData("RebuildRelease", "sp-viewer", "custom-goal", true, "custom-goal", true, false)]
    [InlineData("PackRebuild", "demo", "-", false, "release-x64", true, false)]
    [InlineData("PackRebuild", "demo", "custom-goal", true, "custom-goal", true, false)]
    [InlineData("VS", "demo", "-", false, "debug-x64", false, true)]
    [InlineData("Clean", "demo", "-", true, "debug-x86", true, false)]
    public void MapsLegacyModesAndTargetSelection(
        string mode, string product, string goal, bool x86, string expectedGoal, bool softClean, bool openSolution)
    {
        var path = WriteSettings($"""
            <Settings><Presets><Preset>
              <Products><string>{product}</string></Products>
              <BuildMode>{mode}</BuildMode>
              <Goal>{goal}</Goal>
              <X86>{XmlConvert.ToString(x86)}</X86>
              <SoftClean>1</SoftClean>
              <LoadSolution>{XmlConvert.ToString(openSolution)}</LoadSolution>
            </Preset></Presets></Settings>
            """);

        var result = CsaBariProfileImporter.Import(path, []);
        var settings = Assert.Single(result.Profiles).Settings;

        Assert.Equal(BariOperation.Build, settings.Operation);
        Assert.Equal(product, settings.Product);
        Assert.Equal(expectedGoal, settings.Goal);
        Assert.Equal(openSolution, settings.OpenSolution);
        Assert.Equal(softClean, settings.SoftClean);
        Assert.Empty(result.SkippedProfiles);
        Assert.Empty(result.Warnings);
    }

    [Theory]
    [InlineData("Test", "<string>demo</string>", "-", "false", CsaBariProfileSkipReason.UnsupportedOperation)]
    [InlineData("Pack", "<string>demo</string>", "-", "false", CsaBariProfileSkipReason.UnsupportedOperation)]
    [InlineData("PackRebuild", "<string>demo</string>", "-", "true", CsaBariProfileSkipReason.DeleteBuildFolders)]
    [InlineData("RebuildDebug", "<string>demo</string>", "-", "true", CsaBariProfileSkipReason.DeleteBuildFolders)]
    [InlineData("BuildDebug", "<string>demo</string><string>other</string>", "-", "false", CsaBariProfileSkipReason.MultipleProducts)]
    [InlineData("BuildDebug", "<string>--open</string>", "-", "false", CsaBariProfileSkipReason.InvalidProfile)]
    [InlineData("BuildDebug", "<string>demo</string>", "debug-x64 --open", "false", CsaBariProfileSkipReason.InvalidProfile)]
    [InlineData("BuildDebug", "<string>demo</string>", "-", "maybe", CsaBariProfileSkipReason.InvalidProfile)]
    [InlineData("Clean", "<string>demo</string>", "custom-goal", "false", CsaBariProfileSkipReason.InvalidProfile)]
    public void RejectsUnsupportedOrInvalidBuildActions(
        string mode, string products, string goal, string deleteBuildFolders, CsaBariProfileSkipReason reason)
    {
        var path = WriteSettings($"""
            <Settings><Presets><Preset_x0020_Label>
              <Products>{products}</Products>
              <BuildMode>{mode}</BuildMode>
              <Goal>{goal}</Goal>
              <DeleteBuildFolders>{deleteBuildFolders}</DeleteBuildFolders>
            </Preset_x0020_Label></Presets></Settings>
            """);

        var result = CsaBariProfileImporter.Import(path, []);

        Assert.Empty(result.Profiles);
        Assert.Empty(result.Warnings);
        Assert.Equal(new CsaBariProfileImportIssue("Preset Label", reason, mode), Assert.Single(result.SkippedProfiles));
    }

    [Fact]
    public void ReimportLeavesConflictingProfilesAndRenamedImportsAlone()
    {
        var path = WriteSettings("""
            <Settings><Presets>
              <first><Name>Local build</Name><Products><string>demo</string></Products>
                <Output>legacy-output</Output><BuildMode>BuildDebug</BuildMode></first>
              <second><Name>Also runs demo</Name><Products><string>demo</string></Products>
                <BuildMode>BuildDebug</BuildMode></second>
              <third><Name>Existing match</Name><Products><string>demo</string></Products>
                <BuildMode>BuildDebug</BuildMode></third>
            </Presets></Settings>
            """);
        var existing = new BuildProfile(Guid.NewGuid(), "LOCAL BUILD", new BuildSettings { Product = "other", Goal = "debug-x64" });
        var reserved = existing with { Id = Guid.NewGuid(), Name = "Local build (CsaBari)" };
        var equivalent = existing with
        {
            Id = Guid.NewGuid(),
            Name = "existing match",
            Settings = new BuildSettings { Product = "demo", Goal = "debug-x64" }
        };
        var current = new List<BuildProfile> { existing, reserved, equivalent };

        var first = CsaBariProfileImporter.Import(path, current);

        Assert.Equal(1, first.DuplicateCount);
        Assert.Equal(["Local build (CsaBari 2)", "Also runs demo"], first.Profiles.Select(profile => profile.Name));
        Assert.Equal(first.Profiles[0].Name, Assert.Single(first.Warnings).ProfileName);
        Assert.Equal([existing, reserved, equivalent], current);
        current.Add(first.Profiles[0] with { Name = "Renamed build" });
        current.Add(first.Profiles[1]);

        var second = CsaBariProfileImporter.Import(path, current);

        Assert.Equal(3, second.DuplicateCount);
        Assert.Empty(second.Profiles);
        Assert.Empty(second.Warnings);
    }

    [Fact]
    public void ReimportRecognizesTheOldIdentityOfARenamedCleanProfile()
    {
        var path = WriteSettings("""
            <Settings><Presets><Preset>
              <Name>Legacy clean</Name><Products><string>demo</string></Products>
              <BuildMode>Clean</BuildMode><SoftClean>true</SoftClean>
            </Preset></Presets></Settings>
            """);
        var oldProfile = new BuildProfile(Guid.Parse("1bbfff78-b5a6-48e4-76f4-8f76f7aac7d0"),
            "Renamed cleanup", new BuildSettings { SoftClean = true });

        var result = CsaBariProfileImporter.Import(path, [oldProfile]);

        Assert.Empty(result.Profiles);
        Assert.Equal(1, result.DuplicateCount);
    }

    [Fact]
    public void RefusesDocumentTypesAndUnrelatedXml()
    {
        var path = WriteSettings("<!DOCTYPE Settings><Settings />");
        Assert.Throws<XmlException>(() => CsaBariProfileImporter.Import(path, []));

        path = WriteSettings("<Configuration />");
        Assert.Throws<InvalidDataException>(() => CsaBariProfileImporter.Import(path, []));
    }

    [Fact]
    public void EmptyPresetListReturnsAnEmptyPreview()
    {
        var result = CsaBariProfileImporter.Import(WriteSettings("<Settings><Presets /></Settings>"), []);

        Assert.Empty(result.Profiles);
        Assert.Empty(result.SkippedProfiles);
        Assert.Empty(result.Warnings);
        Assert.Equal(0, result.DuplicateCount);
    }

    public void Dispose() => Directory.Delete(root, recursive: true);

    private string WriteSettings(string xml)
    {
        var path = Path.Combine(root, "settings.xml");
        File.WriteAllText(path, xml);
        return path;
    }
}