using System.Text;
using Barbarian.Core;

namespace Barbarian.Tests;

public sealed class PinTests : IDisposable
{
    private const string OldCore = "aaaa1111bbbb";
    private const string OldMath = "4455_aabb11223344_Fsynthetic_vs2022";
    private const string OldGdt = "1122aabb";
    private const string NewCore = "cccc3333dddd";
    private const string NewMath = "9200_ccdd33445566_Fsynthetic_vs2022";
    private const string NewGdt = "3344ccdd";

    private readonly string tempDirectory = Directory.CreateTempSubdirectory("barbarian-pin-").FullName;
    private readonly PinService service = new();

    private string ManifestPath => Path.Combine(tempDirectory, "suite.yaml");
    private string BinRepos => Path.Combine(tempDirectory, "Binary repository");

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void UpdatesOnlyExactVersionSpansWithBomCommentsEncodingAndMixedLineEndings(bool utf16)
    {
        Encoding encoding = utf16 ? new UnicodeEncoding(false, true) : new UTF8Encoding(true, true);
        WriteManifest(Manifest(), encoding);
        PopulateEngine(NewCore);
        PopulateMath(NewMath);
        PopulateGdt(NewGdt);
        var before = service.Read(tempDirectory);

        Assert.Equal(new[] { OldCore, OldMath, OldGdt }, before.Families.Select(family => family.Version));
        Assert.All(before.Families, family => Assert.Null(family.Error));

        var result = service.Apply(before, new Dictionary<PinFamily, string>
        {
            [PinFamily.ThreeDCore] = NewCore,
            [PinFamily.MathLib] = NewMath,
            [PinFamily.GDnTlib] = NewGdt
        }, BinRepos);

        Assert.True(result.Success, DisplayIssues(result));
        Assert.True(result.Changed);
        Assert.Equal(BytesFor(Manifest(NewCore, NewMath, NewGdt), encoding), File.ReadAllBytes(ManifestPath));
        Assert.Equal("010.2.3.4", SuiteCatalog.Load(tempDirectory).Version);
        Assert.Equal(new[] { NewCore, NewMath, NewGdt }, service.Read(tempDirectory).Families.Select(family => family.Version));
        Assert.Empty(Directory.GetFiles(tempDirectory, ".barbarian-*"));
    }

    [Fact]
    public void UnchangedPinsNeedNoReachableBinaryRepository()
    {
        var original = WriteManifest(Manifest());

        var result = service.Apply(service.Read(tempDirectory), new Dictionary<PinFamily, string>
        {
            [PinFamily.MathLib] = OldMath
        }, BinRepos);

        Assert.True(result.Success);
        Assert.False(result.Changed);
        Assert.Equal(original, File.ReadAllBytes(ManifestPath));
    }

    [Fact]
    public void IncompleteEngineAndMissingGdtXmlKeepValidMathEditUnapplied()
    {
        var original = WriteManifest(Manifest());
        PopulateEngine(NewCore);
        PopulateMath(NewMath);
        PopulateGdt(NewGdt);
        File.Delete(Path.Combine(BinRepos, "x64", "3DCore.FULL", NewCore, "CTBridge.dll"));
        File.Delete(Path.Combine(BinRepos, "x64", "gdntlib", "Revision_" + NewGdt, "kotemgdt.xml"));

        var result = service.Apply(service.Read(tempDirectory), new Dictionary<PinFamily, string>
        {
            [PinFamily.ThreeDCore] = NewCore,
            [PinFamily.MathLib] = NewMath,
            [PinFamily.GDnTlib] = NewGdt
        }, BinRepos);

        Assert.False(result.Success);
        Assert.Collection(result.Issues,
            issue =>
            {
                Assert.Equal(PinFamily.ThreeDCore, issue.Family);
                Assert.Equal(PinIssueKind.MissingFile, issue.Kind);
                Assert.EndsWith("CTBridge.dll", issue.Path);
            },
            issue =>
            {
                Assert.Equal(PinFamily.GDnTlib, issue.Family);
                Assert.Equal(PinIssueKind.MissingFile, issue.Kind);
                Assert.Contains("kotemgdt.xml", issue.Path);
            });
        Assert.Equal(original, File.ReadAllBytes(ManifestPath));
    }

    [Fact]
    public void UnavailableRepositoryAndUnversionedFallbackAreDistinct()
    {
        var original = WriteManifest(Manifest());
        var snapshot = service.Read(tempDirectory);
        var changes = new Dictionary<PinFamily, string> { [PinFamily.MathLib] = NewMath };

        var unavailable = service.Apply(snapshot, changes, BinRepos);
        Assert.Equal(PinIssueKind.RepositoryUnavailable, Assert.Single(unavailable.Issues).Kind);

        Touch("x64", "MathLib.SPRESV_w_LIC", "BESTFIT.DLL");
        Touch("x64", "MathLib.SPRESV_w_LIC", "SFLOAD.DLL");
        Touch("x64", "MathLib.SPRESV_w_LIC", "SFSURF.DLL");
        var missing = service.Apply(snapshot, changes, BinRepos);
        Assert.Equal(PinIssueKind.MissingFile, Assert.Single(missing.Issues).Kind);
        Assert.Equal(original, File.ReadAllBytes(ManifestPath));
    }

    [Fact]
    public void EngineRejectsUnexpectedPackContents()
    {
        var original = WriteManifest(Manifest());
        PopulateEngine(NewCore);
        Touch("x64", "3DCore.SPRESV", NewCore, "debug-only.dll");

        var result = service.Apply(service.Read(tempDirectory), new Dictionary<PinFamily, string>
        {
            [PinFamily.ThreeDCore] = NewCore
        }, BinRepos);

        Assert.Equal(PinIssueKind.UnexpectedFile, Assert.Single(result.Issues).Kind);
        Assert.Equal(original, File.ReadAllBytes(ManifestPath));
    }

    [Fact]
    public void ChecksPatternsForTheRequestedArchitectureAndBothViewerStates()
    {
        WriteManifest(Manifest());
        PopulateMath(NewMath, "Win32");

        var snapshot = service.Read(tempDirectory);
        var changes = new Dictionary<PinFamily, string> { [PinFamily.MathLib] = NewMath };
        var wrongArchitecture = service.Apply(snapshot, changes, BinRepos);
        var rightArchitecture = service.Apply(snapshot, changes, BinRepos, architecture: "x86");

        Assert.Equal(PinIssueKind.MissingFile, Assert.Single(wrongArchitecture.Issues).Kind);
        Assert.True(rightArchitecture.Success, DisplayIssues(rightArchitecture));
    }

    [Fact]
    public void MixedFamilyExposesVariantsAndRejectsAnEdit()
    {
        var manifest = Manifest().Replace($"MathLib.FULL/{OldMath}/SFUSER.DLL",
            "MathLib.FULL/other_identifier/SFUSER.DLL", StringComparison.Ordinal);
        var original = WriteManifest(manifest);
        var snapshot = service.Read(tempDirectory);
        var math = Assert.Single(snapshot.Families, family => family.Family == PinFamily.MathLib);

        Assert.True(math.IsMixed);
        Assert.Null(math.Version);
        Assert.Contains(new PinVariant("MathLib.FULL", "other_identifier"), math.Variants);

        var result = service.Apply(snapshot, new Dictionary<PinFamily, string> { [PinFamily.MathLib] = NewMath }, BinRepos);

        Assert.Equal(PinIssueKind.MixedVersions, Assert.Single(result.Issues).Kind);
        Assert.Equal(original, File.ReadAllBytes(ManifestPath));
    }

    [Theory]
    [InlineData("../alternate")]
    [InlineData(@"..\alternate")]
    [InlineData("COM1.bin")]
    [InlineData("identifier.")]
    [InlineData("inside%2Foutside")]
    public void RejectsUnsafeVersionSegments(string version)
    {
        var original = WriteManifest(Manifest());

        var result = service.Apply(service.Read(tempDirectory),
            new Dictionary<PinFamily, string> { [PinFamily.GDnTlib] = version }, BinRepos);

        Assert.Equal(PinIssueKind.InvalidVersion, Assert.Single(result.Issues).Kind);
        Assert.Equal(original, File.ReadAllBytes(ManifestPath));
    }

    [Fact]
    public void ConflictLeavesEvenSameLengthExternalEditsIntact()
    {
        WriteManifest(Manifest());
        PopulateMath(NewMath);
        var snapshot = service.Read(tempDirectory);
        var intervening = WriteManifest(Manifest().Replace("010.2.3.4", "010.2.3.5", StringComparison.Ordinal));

        var result = service.Apply(snapshot, new Dictionary<PinFamily, string> { [PinFamily.MathLib] = NewMath }, BinRepos);

        Assert.Equal(PinIssueKind.ManifestChanged, Assert.Single(result.Issues).Kind);
        Assert.Equal(intervening, File.ReadAllBytes(ManifestPath));
        Assert.Empty(Directory.GetFiles(tempDirectory, ".barbarian-*"));
    }

    [Fact]
    public async Task ConcurrentWritersObserveTheFirstCompleteManifestReplacement()
    {
        WriteManifest(Manifest());
        PopulateMath(NewMath);
        PopulateGdt(NewGdt);
        var snapshot = service.Read(tempDirectory);
        var results = await Task.WhenAll(
            Task.Run(() => service.Apply(snapshot, new Dictionary<PinFamily, string>
            {
                [PinFamily.MathLib] = NewMath
            }, BinRepos)),
            Task.Run(() => service.Apply(snapshot, new Dictionary<PinFamily, string>
            {
                [PinFamily.GDnTlib] = NewGdt
            }, BinRepos)));

        var success = Assert.Single(results, result => result.Success);
        Assert.True(success.Changed);
        Assert.Equal(PinIssueKind.ManifestChanged, Assert.Single(Assert.Single(results, result => !result.Success).Issues).Kind);
        var expected = results[0].Success ? Manifest(math: NewMath) : Manifest(gdt: NewGdt);
        Assert.Equal(BytesFor(expected, new UTF8Encoding(false)), File.ReadAllBytes(ManifestPath));
    }

    public void Dispose() => Directory.Delete(tempDirectory, recursive: true);

    private static string Manifest(string core = OldCore, string math = OldMath, string gdt = OldGdt) => $$"""
        # Synthetic manifest with multibyte text π κ 🚀 before the URI positions.
        version: 010.2.3.4
        fs-repositories:
          - when x64:
              - "$BINREPOS/x64/%NAME/%FILENAME.%EXT.%VERSION"
              - when viewer:
                  - "$BINREPOS/x64/%NAME/Revision_%VERSION/hidden/%FILENAME.%EXT"
              - when not viewer:
                  - "$BINREPOS/x64/%NAME/Revision_%VERSION/%FILENAME.%EXT"
              - "$BINREPOS/x64/%NAME/%FILENAME.%EXT"
          - when x86:
              - "$BINREPOS/Win32/%NAME/%FILENAME.%EXT.%VERSION"
              - when viewer:
                  - "$BINREPOS/Win32/%NAME/Revision_%VERSION/hidden/%FILENAME.%EXT"
              - when not viewer:
                  - "$BINREPOS/Win32/%NAME/Revision_%VERSION/%FILENAME.%EXT"
        aliases:
          3dcore:
            - when viewer:
                - fsrepo://3DCore.SPRESV/{{core}}/Kotem3DC.CLR.dll
                - { uri: 'fsrepo://3DCore.SPRESV/{{core}}/Kotem3DC.dll', type: Runtime }
                - { uri: "fsrepo://3DCore.SPRESV/{{core}}/tbb12.dll", type: Runtime }
            - when not viewer:
                - fsrepo://3DCore.FULL/{{core}}/Kotem3DC.CLR.dll
                - { uri: 'fsrepo://3DCore.FULL/{{core}}/Kotem3DC.dll', type: Runtime }
                - { uri: "fsrepo://3DCore.FULL/{{core}}/tbb12.dll", type: Runtime }
            - { uri: 'fsrepo://3DCore.FULL/{{core}}/CTBridge.dll', type: Runtime }
          3dcore-com:
            - when viewer:
                - fsrepo://3DCore.SPRESV/{{core}}/Kotem3DC.Wrapper.dll
                - fsrepo://3DCore.SPRESV/{{core}}/Kotem3DC.COM.dll
            - when not viewer:
                - fsrepo://3DCore.FULL/{{core}}/Kotem3DC.Wrapper.dll
                - fsrepo://3DCore.FULL/{{core}}/Kotem3DC.COM.dll
          filter:
            - when viewer:
                - fsrepo://3DCore.SPRESV/{{core}}/FilterDotnetIf.dll
                - fsrepo://3DCore.SPRESV/{{core}}/Filter.dll
            - when not viewer:
                - fsrepo://3DCore.FULL/{{core}}/FilterDotnetIf.dll
                - fsrepo://3DCore.FULL/{{core}}/Filter.dll
          mathlibCommon:
            - when viewer:
                - { uri: "fsrepo://MathLib.SPRESV_w_LIC/{{math}}/BESTFIT.DLL", type: Runtime }
                - { uri: "fsrepo://MathLib.SPRESV_w_LIC/{{math}}/SFLOAD.DLL", type: Runtime }
            - when not viewer:
                - { uri: "fsrepo://MathLib.FULL/{{math}}/BESTFIT.DLL", type: Runtime }
                - { uri: "fsrepo://MathLib.FULL/{{math}}/SFLOAD.DLL", type: Runtime }
            - { uri: "fsrepo://MathLib.FULL/{{math}}/SFUSER.DLL", type: Runtime }
            - fsrepo://MathLib.XTRA/{{OldMath}}/license.dll
          mathlib:
            - fsrepo://MathLib.SPRESV_w_LIC/{{math}}/SFSURF.DLL
            - fsrepo://MathLib.FULL/{{math}}/SFSURF.DLL
            - alias://mathlibCommon
          gdntlib:
            - fsrepo://gdntlib-spresv/{{gdt}}/kotemgdt.dll
            - fsrepo://gdntlib/{{gdt}}/kotemgdt.dll
            - fsrepo://gdntlib/{{gdt}}/kotemgdt.xml
          unrelated:
            - fsrepo://3DCore.FULL/{{OldCore}}/other.dll
          # Local commented sample: fsrepo://3DCore.FULL/{{OldCore}}/Kotem3DC.dll
        """.ReplaceLineEndings("\r\n").Replace("aliases:\r\n", "aliases:\n", StringComparison.Ordinal);

    private byte[] WriteManifest(string content, Encoding? encoding = null)
    {
        var bytes = BytesFor(content, encoding ?? new UTF8Encoding(false));
        File.WriteAllBytes(ManifestPath, bytes);
        return bytes;
    }

    private static byte[] BytesFor(string content, Encoding encoding) =>
        [.. encoding.GetPreamble(), .. encoding.GetBytes(content)];

    private void PopulateEngine(string version)
    {
        foreach (var pack in new[] { "3DCore.SPRESV", "3DCore.FULL" })
        {
            string[] files =
            [
                "3DCore.ini.ok", "CommonDependencies.bat", "Dependencies.bat", "Filter.dll", "Filter.ini.ok",
                "FilterDotnetIf.dll", "Kotem3DC.CLR.dll", "Kotem3DC.COM.dll", "Kotem3DC.dll",
                "Kotem3DC.WindowsForms.dll", "Kotem3DC.Wrapper.dll", "tbb12.dll"
            ];

            foreach (var file in files)
            {
                Touch("x64", pack, version, file);
            }
        }

        Touch("x64", "3DCore.FULL", version, "CTBridge.dll");
    }

    private void PopulateMath(string version, string directory = "x64")
    {
        foreach (var file in new[] { "BESTFIT.DLL", "SFLOAD.DLL", "SFSURF.DLL" })
        {
            Touch(directory, "MathLib.SPRESV_w_LIC", file + "." + version);
            Touch(directory, "MathLib.FULL", file + "." + version);
        }

        Touch(directory, "MathLib.FULL", "SFUSER.DLL." + version);
    }

    private void PopulateGdt(string version)
    {
        Touch("x64", "gdntlib-spresv", "Revision_" + version, "hidden", "kotemgdt.dll");
        Touch("x64", "gdntlib", "Revision_" + version, "kotemgdt.dll");
        Touch("x64", "gdntlib", "Revision_" + version, "kotemgdt.xml");
    }

    private void Touch(params string[] relativePath)
    {
        var path = Path.Combine(BinRepos, Path.Combine(relativePath));
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, "Synthetic payload");
    }

    private static string DisplayIssues(PinApplyResult result) => string.Join(Environment.NewLine, result.Issues);
}
