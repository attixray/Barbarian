using Barbarian.Core;

namespace Barbarian.Tests;

public sealed class WorkflowCoreTests
{
    [Fact]
    public void BuildArgumentsAndClipboardFollowTheSameOrderedInvocation()
    {
        using var root = new WorkflowTestDirectory();
        var bari = Path.Combine(root.Path, "Bari's tools", "bari.exe");
        var build = BariInvocation.Create(bari, root.Path, new BuildSettings
        {
            Product = "sp-viewer",
            Goal = "viewer-release-x64",
            Logging = BariLogging.Verbose,
            OpenSolution = true
        });
        Assert.Equal(new[] { "-v", "--target", "viewer-release-x64", "build", "sp-viewer" }, build.Arguments);
        Assert.Equal($"& '{bari.Replace("'", "''")}' -v --target viewer-release-x64 build sp-viewer", build.ToPowerShell());

        var rebuild = BariInvocation.Create(bari, root.Path, new BuildSettings
        {
            Product = "regtest",
            Goal = "debug-x64",
            Operation = BariOperation.Rebuild,
            SoftClean = true,
            KeepReferences = true
        });
        Assert.Equal(new[] { "--target", "debug-x64", "rebuild", "--soft-clean", "--keep-references", "regtest" }, rebuild.Arguments);

        var clean = BariInvocation.Create(bari, root.Path, new BuildSettings
        {
            Product = "regtest",
            Goal = "debug-x64",
            Operation = BariOperation.Clean,
            Logging = BariLogging.Quiet,
            SoftClean = true
        });
        Assert.Equal(new[] { "-q", "--target", "debug-x64", "clean", "--soft-clean" }, clean.Arguments);

        var solution = BariInvocation.Create(bari, root.Path, new BuildSettings
        {
            Product = "some's product",
            Goal = "debug-x64",
            Operation = BariOperation.GenerateSolution,
            OpenSolution = true
        });
        Assert.Equal(new[] { "--target", "debug-x64", "vs", "--open", "some's product" }, solution.Arguments);
        Assert.EndsWith("vs --open 'some''s product'", solution.ToPowerShell(), StringComparison.Ordinal);
    }

    [Fact]
    public void ProfileMatchingUsesEffectiveOperationAndLaunchSettings()
    {
        var settings = new BuildSettings { Product = "sp", Goal = "debug", StartupOverride = @"bin\Product.exe" };
        Assert.True(settings.EffectivelyEquals(settings with { SoftClean = true, OpenSolution = true, StartupOverride = "./inside/../bin/product.exe" }));
        Assert.False(settings.EffectivelyEquals(settings with { SolutionOverride = "nonstandard.sln" }));
        Assert.False(settings.EffectivelyEquals(settings with { StartupOverride = "another.exe" }));
        Assert.False(settings.EffectivelyEquals(settings with { Goal = "release" }));
        var rebuild = settings with { Operation = BariOperation.Rebuild };
        Assert.False(rebuild.EffectivelyEquals(rebuild with { KeepReferences = true }));
        Assert.True(rebuild.EffectivelyEquals(rebuild with { OpenSolution = true }));
    }

    [Fact]
    public void SettingsRoundTripProfilesAndWorkingValuesIndependentlyAndRecoverBackup()
    {
        using var data = new WorkflowTestDirectory();
        var store = new SettingsStore(data.Path);
        var settings = store.Load();
        Assert.Equal(AppLanguage.English, settings.Language);
        Assert.Equal(AppTheme.System, settings.Theme);
        Assert.Equal(AppAccent.Orange, settings.AccentColor);
        Assert.Equal(AccentIntensity.Medium, settings.ColorIntensity);
        Assert.Equal(14, settings.FontSize);
        Assert.Equal(BackgroundImage.Highlands, settings.Background);
        Assert.Equal(UserSettings.DefaultVisibleProfiles, settings.VisibleProfiles);
        Assert.False(settings.LaunchWhenFinished);
        Assert.Equal(CommandShell.Cmd, settings.CommandShell);
        Assert.Equal(BariOperation.Build, settings.RunMode);

        var profile = new BuildProfile(Guid.NewGuid(), "Daily", new BuildSettings { Product = "sp", Goal = "debug" });
        settings.Profiles.Add(profile);
        settings.WorkingSettings = profile.Settings with { Logging = BariLogging.Verbose };
        settings.Language = AppLanguage.Hungarian;
        settings.AccentColor = AppAccent.System;
        settings.ColorIntensity = AccentIntensity.Low;
        settings.CommandShell = CommandShell.PowerShell;
        settings.RunMode = BariOperation.Pack;
        settings.LogExpanded = false;
        settings.LaunchWhenFinished = true;
        settings.StartAtSignIn = true;
        settings.CloseToTray = true;
        settings.GitClient = new GitClientSettings { Kind = GitClientKind.Custom, Executable = "example", Arguments = ["-C", "{worktree}"] };
        var firstRepo = Path.Combine(data.Path, "repo A");
        var secondRepo = Path.Combine(data.Path, "repo B");
        var linkedCheckout = Path.Combine(data.Path, "linked repo A");
        settings.RememberRepository(firstRepo, linkedCheckout);
        settings.RememberRepository(secondRepo, secondRepo);
        store.Save(settings);

        var restored = new SettingsStore(data.Path).Load();
        Assert.Equal(profile, Assert.Single(restored.Profiles));
        Assert.Equal(BariLogging.Verbose, restored.WorkingSettings.Logging);
        Assert.Equal(AppLanguage.Hungarian, restored.Language);
        Assert.Equal(AppAccent.System, restored.AccentColor);
        Assert.Equal(AccentIntensity.Low, restored.ColorIntensity);
        Assert.Equal(CommandShell.PowerShell, restored.CommandShell);
        Assert.Equal(BariOperation.Pack, restored.RunMode);
        Assert.False(restored.LogExpanded);
        Assert.True(restored.LaunchWhenFinished);
        Assert.True(restored.StartAtSignIn);
        Assert.True(restored.CloseToTray);
        Assert.Equal(new[] { secondRepo, firstRepo }, restored.Repositories.Select(item => item.Root));
        Assert.Equal(linkedCheckout, restored.Repositories[1].LastWorktree);
        Assert.Equal(new[] { "-C", "{worktree}" }, restored.GitClient.Arguments);

        restored.Background = BackgroundImage.None;
        restored.VisibleProfiles = 7;
        store.Save(restored);
        var reloaded = new SettingsStore(data.Path).Load();
        Assert.Equal(BackgroundImage.None, reloaded.Background);
        Assert.Equal(7, reloaded.VisibleProfiles);

        restored.VisibleProfiles = 0;
        store.Save(restored);
        Assert.Equal(UserSettings.DefaultVisibleProfiles, new SettingsStore(data.Path).Load().VisibleProfiles);
        restored.VisibleProfiles = 50;
        store.Save(restored);
        Assert.Equal(UserSettings.MaxVisibleProfiles, new SettingsStore(data.Path).Load().VisibleProfiles);
        Assert.Equal(12, UserSettings.MaxVisibleProfiles);
        restored.VisibleProfiles = 7;

        restored.LaunchWhenFinished = false;
        restored.FontSize = 18;
        restored.RunMode = BariOperation.Rebuild;
        store.Save(restored);
        Assert.False(new SettingsStore(data.Path).Load().LaunchWhenFinished);
        File.WriteAllText(Path.Combine(data.Path, "settings.json"), "{");
        var recovered = store.Load();
        Assert.Equal(14, recovered.FontSize);
        Assert.Equal(BariOperation.Pack, recovered.RunMode);
        Assert.NotNull(store.LoadError);
        Assert.Equal(profile, Assert.Single(recovered.Profiles));
    }

    [Theory]
    [InlineData("Rebuild")]
    [InlineData("Clean")]
    [InlineData("GenerateSolution")]
    public void LegacyOperationMigratesToGlobalModeWhileRetainingProfileOptions(string legacyOperation)
    {
        using var data = new WorkflowTestDirectory();
        var path = Path.Combine(data.Path, "settings.json");
        var product = legacyOperation == "Clean" ? "" : "sp-all";
        File.WriteAllText(path, $$"""
            {
              "schemaVersion": 1,
              "settings": {
                "profiles": [
                  {
                    "id": "341848d1-2996-4498-957a-aa9abfc2fa0a",
                    "name": "Legacy profile",
                    "settings": {
                      "operation": "{{legacyOperation}}",
                      "product": "{{product}}",
                      "goal": "release-x64",
                      "logging": "Verbose",
                      "softClean": true,
                      "keepReferences": true,
                      "openSolution": true,
                      "runTestsAfterBuild": true,
                      "solutionVariant": "WithTests",
                      "startupOverride": "example.exe",
                      "solutionOverride": "custom.sln"
                    }
                  }
                ],
                "workingSettings": { "operation": "Rebuild", "product": "sp" }
              }
            }
            """);
        var store = new SettingsStore(data.Path);

        var settings = store.Load();

        Assert.Equal(BariOperation.Build, settings.RunMode);
        Assert.Equal(BariOperation.Build, settings.WorkingSettings.Operation);
        var profile = Assert.Single(settings.Profiles);
        Assert.Equal(Guid.Parse("341848d1-2996-4498-957a-aa9abfc2fa0a"), profile.Id);
        Assert.Equal("Legacy profile", profile.Name);
        Assert.Equal(new BuildSettings
        {
            Product = product,
            Goal = "release-x64",
            Logging = BariLogging.Verbose,
            SoftClean = true,
            KeepReferences = true,
            OpenSolution = true,
            RunTestsAfterBuild = true,
            SolutionVariant = BariSolutionVariant.WithTests,
            StartupOverride = "example.exe",
            SolutionOverride = "custom.sln"
        }, profile.Settings);

        settings.RunMode = BariOperation.Rebuild;
        store.Save(settings);
        Assert.DoesNotContain("\"operation\"", File.ReadAllText(path), StringComparison.OrdinalIgnoreCase);
        var restored = store.Load();
        Assert.Equal(BariOperation.Rebuild, restored.RunMode);
        Assert.Equal(profile, Assert.Single(restored.Profiles));
    }

    [Theory]
    [InlineData("\"Clean\"")]
    [InlineData("\"GenerateSolution\"")]
    [InlineData("\"NotARunMode\"")]
    [InlineData("4")]
    [InlineData("{}")]
    [InlineData("null")]
    public void InvalidStoredRunModeFallsBackToBuildWithoutLosingOtherSettings(string json)
    {
        using var data = new WorkflowTestDirectory();
        File.WriteAllText(Path.Combine(data.Path, "settings.json"), $$"""
            { "schemaVersion": 1, "settings": { "runMode": {{json}}, "fontSize": 18 } }
            """);
        var store = new SettingsStore(data.Path);

        var settings = store.Load();

        Assert.Equal(BariOperation.Build, settings.RunMode);
        Assert.Equal(18, settings.FontSize);
        Assert.Null(store.LoadError);
    }

    [Fact]
    public void EffectiveSnapshotsUseGlobalModesWhileProfileComparisonPreservesAllOptions()
    {
        var legacy = new BuildSettings { Product = "sp", Operation = BariOperation.GenerateSolution, SoftClean = true,
            KeepReferences = true, OpenSolution = true, RunTestsAfterBuild = true };
        var profile = legacy.AsProfile();
        Assert.Equal(BariOperation.Build, profile.Operation);
        foreach (var mode in new[] { BariOperation.Build, BariOperation.Rebuild, BariOperation.Pack })
        {
            var snapshot = legacy.ForRunMode(mode);
            Assert.Equal(mode, snapshot.Operation);
            Assert.Equal(profile, snapshot.AsProfile());
            Assert.True(profile.ProfileEquals(snapshot));
        }

        Assert.False(profile.ProfileEquals(profile with { SoftClean = false }));
        Assert.False(profile.ProfileEquals(profile with { KeepReferences = false }));
        Assert.False(profile.ProfileEquals(profile with { OpenSolution = false }));
        Assert.False(profile.ProfileEquals(profile with { RunTestsAfterBuild = false }));
    }

    [Fact]
    public void WorktreePorcelainKeepsSpacesAndSeparatesAvailabilityFromGitState()
    {
        using var root = new WorkflowTestDirectory();
        var main = Directory.CreateDirectory(Path.Combine(root.Path, "main repo")).FullName;
        var detached = Directory.CreateDirectory(Path.Combine(root.Path, "linked & test")).FullName;
        var missing = Path.Combine(root.Path, "missing repo");
        var bare = Path.Combine(root.Path, "bare repo");
        var porcelain = $"worktree {main}\0HEAD 1234567890\0branch refs/heads/team/topic\0\0" +
                        $"worktree {detached}\0HEAD 0123456789\0detached\0locked in use\0\0" +
                        $"worktree {missing}\0HEAD 3456789098\0branch refs/heads/old\0prunable Directory absent\0\0" +
                        $"worktree {bare}\0bare\0\0";

        var worktrees = GitWorktreeService.ParsePorcelain(porcelain);
        Assert.Equal(3, worktrees.Count);
        Assert.Equal("team/topic", worktrees[0].Branch);
        Assert.Equal(detached, worktrees[1].Path);
        Assert.True(worktrees[1].IsDetached);
        Assert.True(worktrees[1].IsAvailable);
        Assert.Equal("01234567", worktrees[1].Revision);
        Assert.False(worktrees[2].IsAvailable);
        Assert.Equal(missing, worktrees[2].Path);
        Assert.Equal("Directory absent", worktrees[2].Error);
    }

    [Fact]
    public void PlayAndSolutionResolutionUseTheSelectedCheckoutAndExistingFiles()
    {
        using var root = new WorkflowTestDirectory();
        using var otherRoot = new WorkflowTestDirectory();
        var settings = new BuildSettings { Product = "sp", Goal = "unknown" };
        var product = new SuiteProduct("sp", ["Main"]);
        var target = Directory.CreateDirectory(Path.Combine(root.Path, "target")).FullName;
        var output = Directory.CreateDirectory(Path.Combine(target, "sp")).FullName;
        var exe = Path.Combine(output, "Main.exe");
        var plain = Path.Combine(target, "sp.sln");
        var withTests = Path.Combine(target, "sp-withtests.sln");
        var custom = Path.Combine(target, "generated.12.sln");

        Assert.False(ExternalTools.ResolveProduct(root.Path, settings, product).IsAvailable);
        File.WriteAllText(exe, "");
        Assert.Equal(exe, ExternalTools.ResolveProduct(root.Path, settings, product).Path);
        Assert.Equal(output, ExternalTools.ResolveProduct(root.Path, settings, product).WorkingDirectory);
        Assert.True(ExternalTools.ResolveProduct(root.Path, settings, product).IsAvailable);
        Assert.False(ExternalTools.ResolveProduct(otherRoot.Path, settings, product).IsAvailable);
        Assert.Equal(LaunchIssue.MultipleStartups, ExternalTools.ResolveProduct(root.Path, settings, product with { Startups = ["One", "Two"] }).Issue);
        Assert.Equal(LaunchIssue.InvalidPath, ExternalTools.ResolveProduct(root.Path, settings with { StartupOverride = "../Main.exe" }, product).Issue);
        File.Delete(exe);
        Assert.False(ExternalTools.ResolveProduct(root.Path, settings, product).IsAvailable);

        Assert.False(ExternalTools.ResolveSolution(root.Path, settings).IsAvailable);
        File.WriteAllText(withTests, "");
        Assert.Equal(withTests, ExternalTools.ResolveSolution(root.Path, settings).Path);
        File.WriteAllText(plain, "");
        Assert.Equal(plain, ExternalTools.ResolveSolution(root.Path, settings).Path);
        Assert.Equal(plain, ExternalTools.ResolveSolution(root.Path, settings).Path);
        Assert.Equal(withTests, ExternalTools.ResolveSolution(root.Path, settings with { RunTestsAfterBuild = true }).Path);
        File.WriteAllText(custom, "");
        Assert.Equal(custom, ExternalTools.ResolveSolution(root.Path, settings with { SolutionOverride = "generated.12.sln" }).Path);
        Assert.False(ExternalTools.ResolveSolution(otherRoot.Path, settings).IsAvailable);
        File.Delete(withTests);
        Assert.Equal(plain, ExternalTools.ResolveSolution(root.Path, settings).Path);
    }

    [Fact]
    public void ExternalGitClientExpandsArgumentTokensWithoutShellParsing()
    {
        using var root = new WorkflowTestDirectory();
        var checkout = Directory.CreateDirectory(Path.Combine(root.Path, "Bob's worktree & changes")).FullName;
        var executable = Path.Combine(root.Path, "stand-in.exe");
        File.WriteAllText(executable, "");
        var target = ExternalTools.ResolveGitClient(new GitClientSettings
        {
            Kind = GitClientKind.Custom,
            Executable = executable,
            Arguments = ["--open", "{worktree}", "--display=one & two"]
        }, checkout);

        Assert.True(target.IsAvailable);
        Assert.Equal(checkout, target.WorkingDirectory);
        Assert.Equal(new[] { "--open", checkout, "--display=one & two" }, target.Arguments);
        File.Delete(executable);
        Assert.Throws<FileNotFoundException>(target.Launch);
    }

    [Fact]
    public async Task WatcherObservesManifestReplacementAndRecreatedTargetOutputs()
    {
        using var root = new WorkflowTestDirectory();
        var target = Path.Combine(root.Path, "target");
        var executable = Path.Combine(target, "product", "Main.exe");
        Directory.CreateDirectory(target);
        var targetObserved = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var manifestObserved = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var executableObserved = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var watcher = new CheckoutWatcher(root.Path, change =>
        {
            if (change.HasFlag(CheckoutChange.Manifest))
            {
                manifestObserved.TrySetResult();
            }
            if (change.HasFlag(CheckoutChange.Outputs) && Directory.Exists(target))
            {
                targetObserved.TrySetResult();
                if (File.Exists(executable))
                {
                    executableObserved.TrySetResult();
                }
            }
        });

        var temporary = Path.Combine(root.Path, ".suite-candidate");
        await File.WriteAllTextAsync(temporary, "version: 1.0.0");
        File.Move(temporary, Path.Combine(root.Path, "suite.yaml"));
        await manifestObserved.Task.WaitAsync(TimeSpan.FromSeconds(10));

        Directory.Move(target, Path.Combine(root.Path, "retired"));
        Directory.CreateDirectory(Path.GetDirectoryName(executable)!);
        await targetObserved.Task.WaitAsync(TimeSpan.FromSeconds(10));
        await File.WriteAllTextAsync(executable, "");
        await executableObserved.Task.WaitAsync(TimeSpan.FromSeconds(10));
    }

    [Fact]
    public void DiskFullExceptionCountsOnceAndIncludesItsStackInErrorFilter()
    {
        var log = new BuildLog();
        log.Append("  SmartCore.csproj -> target/SmartCore.dll");
        log.Append("System.IO.IOException: There is not enough space on the disk.");
        log.Append("   at System.IO.File.Copy(String sourceFileName, String destFileName, Boolean overwrite)");
        log.SetFilters(showErrors: true, showWarnings: false);

        var snapshot = log.Snapshot();
        Assert.Equal(1, snapshot.ErrorCount);
        Assert.Equal(1, snapshot.FirstErrorIndex);
        Assert.Collection(snapshot.Lines,
            header => Assert.Equal(LogSeverity.Error, header.Severity),
            frame => Assert.Equal(LogSeverity.Detail, frame.Severity));
    }

    [Fact]
    public void FiltersAreSharedAndPreserveHintGroupsAndDiagnosticTotals()
    {
        var log = new BuildLog();
        log.Append("Starting...");
        log.Append("Warning: NaviCube object first");
        log.Append("\u001b[33mHints:\u001b[0m");
        log.Append("  Inspect the first model");
        log.Append("");
        log.Append("\u001b[33mWarning: NaviCube object second\u001b[0m");
        log.Append("\u001b[33mHints:\u001b[0m");
        log.Append("    Inspect the second model");
        log.Append("");
        log.Append("  Determining projects to restore...");
        log.Append("  Example.csproj -> target/Example.dll");
        log.Append("Build completed.");
        var unfiltered = log.Snapshot();
        Assert.Equal(12, unfiltered.Lines.Count);
        Assert.Equal(2, unfiltered.WarningCount);
        Assert.Equal(LogSeverity.Detail, unfiltered.Lines[3].Severity);
        Assert.Equal("Warning: NaviCube object second", unfiltered.Lines[5].Text);

        log.SetFilters(showErrors: true, showWarnings: false);
        Assert.Empty(log.Snapshot().Lines);
        log.Append("file.cs(10,4): error CS0001: failed");
        log.Append("  Error continuation retained");
        var errors = log.Snapshot();
        Assert.Equal(2, errors.Lines.Count);
        Assert.Equal(2, errors.WarningCount);
        Assert.Equal(1, errors.ErrorCount);
        Assert.Equal(12, errors.FirstErrorIndex);
        log.SetFilters(showErrors: true, showWarnings: true);
        Assert.Equal(10, log.Snapshot().Lines.Count);
        Assert.DoesNotContain("restore", log.GetVisibleText());
        Assert.DoesNotContain("Example.dll", log.GetVisibleText());
        Assert.DoesNotContain("Starting", log.GetVisibleText(), StringComparison.Ordinal);
        Assert.Contains("    Inspect the second model", log.GetVisibleText(), StringComparison.Ordinal);
        log.SetFilters(showErrors: false, showWarnings: false);
        Assert.Equal(14, log.Snapshot().Lines.Count);
    }
}

internal sealed class WorkflowTestDirectory : IDisposable
{
    public string Path { get; } = Directory.CreateTempSubdirectory("Barbarian-workflow-").FullName;

    public void Dispose() => Directory.Delete(Path, recursive: true);
}
