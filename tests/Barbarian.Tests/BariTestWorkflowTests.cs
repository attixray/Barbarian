using System.Text;
using Barbarian.Core;

namespace Barbarian.Tests;

public sealed class BariTestWorkflowTests
{
    private static readonly TimeSpan timeout = TimeSpan.FromSeconds(20);

    [Theory]
    [InlineData(BariOperation.Build, "sp", true, "build sp|test sp")]
    [InlineData(BariOperation.Rebuild, "sp", true, "rebuild --soft-clean --keep-references sp|test sp")]
    [InlineData(BariOperation.Build, "sp-all", true, "vs sp-all|build sp-all|test sp-all")]
    [InlineData(BariOperation.Rebuild, "sp-all", true, "clean --soft-clean --keep-references|vs sp-all|build sp-all|test sp-all")]
    [InlineData(BariOperation.Build, "sp-all", false, "build sp-all")]
    [InlineData(BariOperation.Rebuild, "sp-all", false, "rebuild --soft-clean --keep-references sp-all")]
    [InlineData(BariOperation.Pack, "sp", false, "rebuild --soft-clean --keep-references sp|pack sp")]
    [InlineData(BariOperation.Pack, "sp", true, "rebuild --soft-clean --keep-references sp|test sp|pack sp")]
    [InlineData(BariOperation.Pack, "sp-all", false, "rebuild --soft-clean --keep-references sp-all|pack sp-all")]
    [InlineData(BariOperation.Pack, "sp-all", true, "clean --soft-clean --keep-references|vs sp-all|build sp-all|test sp-all|pack sp-all")]
    [InlineData(BariOperation.Clean, "sp", true, "clean --soft-clean --keep-references")]
    [InlineData(BariOperation.GenerateSolution, "sp", true, "vs --open sp")]
    public void BuildPlansApplyPostBuildTestsOnlyWhenRequested(
        BariOperation operation, string product, bool runTests, string commands)
    {
        using var root = new WorkflowTestDirectory();
        var bari = Path.Combine(root.Path, "bari.exe");
        var settings = new BuildSettings
        {
            Product = product,
            Goal = "debug-x64",
            Operation = operation,
            Logging = BariLogging.Verbose,
            SoftClean = true,
            KeepReferences = true,
            OpenSolution = true,
            RunTestsAfterBuild = runTests,
            SolutionVariant = BariSolutionVariant.WithoutTests
        };

        var plan = BariInvocation.CreatePlan(bari, root.Path, settings);
        Assert.Equal(commands.Split('|').Select(command => "-v --target debug-x64 " + command),
            plan.Invocations.Select(step => string.Join(' ', step.Arguments)));
        Assert.All(plan.Invocations, step =>
        {
            Assert.Equal(root.Path, step.WorkingDirectory);
            Assert.Equal(bari, step.Executable);
        });
    }

    [Fact]
    public void VisualStudioUsesTheExactRequestedVariantAndHonorsOverrides()
    {
        using var root = new WorkflowTestDirectory();
        var target = Directory.CreateDirectory(Path.Combine(root.Path, "target")).FullName;
        var plain = Path.Combine(target, "sp.sln");
        var withTests = Path.Combine(target, "sp-withtests.sln");
        var custom = Path.Combine(target, "custom.sln");
        var settings = new BuildSettings { Product = "sp", RunTestsAfterBuild = true };
        var wantPlain = settings with { SolutionVariant = BariSolutionVariant.WithoutTests };
        var wantTests = settings with { SolutionVariant = BariSolutionVariant.WithTests, RunTestsAfterBuild = false };

        File.WriteAllText(plain, "");
        Assert.Equal(plain, ExternalTools.ResolveSolution(root.Path, settings).Path);
        Assert.Equal(new LaunchTarget(withTests, target, LaunchIssue.FileMissing),
            ExternalTools.ResolveSolution(root.Path, wantTests));

        File.WriteAllText(withTests, "");
        Assert.Equal(withTests, ExternalTools.ResolveSolution(root.Path, settings).Path);
        Assert.Equal(withTests, ExternalTools.ResolveSolution(root.Path, wantTests).Path);
        Assert.Equal(plain, ExternalTools.ResolveSolution(root.Path, wantPlain).Path);

        File.Delete(plain);
        Assert.Equal(new LaunchTarget(plain, target, LaunchIssue.FileMissing),
            ExternalTools.ResolveSolution(root.Path, wantPlain));
        File.WriteAllText(custom, "");
        Assert.Equal(custom, ExternalTools.ResolveSolution(root.Path, wantPlain with { SolutionOverride = "custom.sln" }).Path);
        Assert.Equal(LaunchIssue.FileMissing, ExternalTools.ResolveSolution(root.Path,
            wantTests with { SolutionOverride = "missing.sln" }).Issue);
    }

    [Fact]
    public void SettingsLoadLegacyDefaultsAndPersistBothOptionsIndependently()
    {
        using var data = new WorkflowTestDirectory();
        File.WriteAllText(Path.Combine(data.Path, "settings.json"), """
            {
              "schemaVersion": 1,
              "settings": {
                "profiles": [
                  { "id": "341848d1-2996-4498-957a-aa9abfc2fa0a", "name": "Build sp", "settings": { "product": "sp" } }
                ],
                "workingSettings": { "product": "sp-all" }
              }
            }
            """);
        var store = new SettingsStore(data.Path);
        var settings = store.Load();
        var legacyProfile = Assert.Single(settings.Profiles);
        Assert.Equal(BariSolutionVariant.Automatic, legacyProfile.Settings.SolutionVariant);
        Assert.False(legacyProfile.Settings.RunTestsAfterBuild);
        Assert.Equal(BariSolutionVariant.Automatic, settings.WorkingSettings.SolutionVariant);
        Assert.False(settings.WorkingSettings.RunTestsAfterBuild);

        settings.Profiles[0] = legacyProfile with
        {
            Settings = legacyProfile.Settings with { SolutionVariant = BariSolutionVariant.WithTests }
        };
        settings.WorkingSettings = settings.WorkingSettings with
        {
            SolutionVariant = BariSolutionVariant.WithoutTests,
            RunTestsAfterBuild = true
        };
        store.Save(settings);

        var restored = store.Load();
        Assert.Equal(settings.Profiles[0], Assert.Single(restored.Profiles));
        Assert.Equal(settings.WorkingSettings, restored.WorkingSettings);
    }

    [Fact]
    public void ProfileMatchingUsesOnlyTheTestSettingsThatAffectItsActions()
    {
        var settings = new BuildSettings { Product = "sp" };
        Assert.False(settings.EffectivelyEquals(settings with { RunTestsAfterBuild = true }));
        Assert.False(settings.EffectivelyEquals(settings with { SolutionVariant = BariSolutionVariant.WithTests }));
        var rebuild = settings with { Operation = BariOperation.Rebuild };
        Assert.False(rebuild.EffectivelyEquals(rebuild with { RunTestsAfterBuild = true }));
        var generate = settings with { Operation = BariOperation.GenerateSolution };
        Assert.True(generate.EffectivelyEquals(generate with { RunTestsAfterBuild = true }));
        var clean = settings with { Operation = BariOperation.Clean };
        Assert.True(clean.EffectivelyEquals(clean with { RunTestsAfterBuild = true }));
        var overridden = settings with { SolutionOverride = "custom.sln" };
        Assert.True(overridden.EffectivelyEquals(overridden with { SolutionVariant = BariSolutionVariant.WithTests }));
    }

    [Theory]
    [InlineData("", "", "", BuildOutcome.Succeeded, 0, 3)]
    [InlineData("exit 5", "", "", BuildOutcome.Failed, 5, 1)]
    [InlineData("[Console]::WriteLine('Error: build failed')", "", "", BuildOutcome.Failed, 0, 1)]
    [InlineData("", "exit 7", "", BuildOutcome.Failed, 7, 2)]
    [InlineData("", "[Console]::WriteLine('Error: tests failed')", "", BuildOutcome.Failed, 0, 2)]
    [InlineData("", "", "exit 11", BuildOutcome.Failed, 11, 3)]
    public async Task RunnerStopsAfterTheFirstFailedStepAndRetainsOneRunLog(
        string buildResult, string testResult, string packResult, BuildOutcome outcome, int exitCode, int executedSteps)
    {
        using var root = new WorkflowTestDirectory();
        var build = PowerShell(root.Path, "[Console]::WriteLine('Building product'); " + buildResult);
        var test = PowerShell(root.Path, "[Console]::WriteLine('Testing product'); " + testResult);
        var pack = PowerShell(root.Path, "[Console]::WriteLine('Packing product'); " + packResult);
        var plan = new BariBuildPlan([build, test, pack]);
        var runner = new BuildRunner();
        var run = runner.Start(plan, "Pack with tests", new BuildSettings
        {
            Operation = BariOperation.Pack,
            RunTestsAfterBuild = true
        });

        var result = await run.Completion.WaitAsync(timeout);

        Assert.Equal(outcome, result.Outcome);
        Assert.Equal(exitCode, result.ExitCode);
        Assert.Equal(3, run.Context.Plan.Invocations.Count);
        Assert.Equal(root.Path, run.Context.Plan.WorkingDirectory);
        var lines = run.Log.Snapshot().Lines.Select(line => line.Text).ToArray();
        Assert.Contains("Building product", lines);
        Assert.Equal(executedSteps >= 2, lines.Contains("Testing product"));
        Assert.Equal(executedSteps == 3, lines.Contains("Packing product"));
        Assert.Equal(executedSteps, lines.Count(line => line.StartsWith("> ", StringComparison.Ordinal)));
        Assert.Null(runner.ActiveRun);
    }

    [Fact]
    public async Task StepHeadersBypassDiagnosticParsingAndResetBothStreams()
    {
        using var root = new WorkflowTestDirectory();
        var script = Path.Combine(root.Path, "build has cycle.ps1");
        await File.WriteAllTextAsync(script,
            "[Console]::WriteLine('Warning: Build stdout'); [Console]::Error.WriteLine('Warning: Build stderr')");
        var build = new BariInvocation(PowerShellPath(), root.Path, ["-NoProfile", "-NonInteractive", "-File", script]);
        var test = PowerShell(root.Path,
            "[Console]::WriteLine('  Test stdout'); [Console]::Error.WriteLine('  Test stderr')");
        var runner = new BuildRunner();
        var run = runner.Start(new BariBuildPlan([build, test]), "Run with tests", new BuildSettings());

        Assert.Equal(BuildOutcome.Succeeded, (await run.Completion.WaitAsync(timeout)).Outcome);
        var log = run.Log.Snapshot();
        Assert.Equal(0, log.ErrorCount);
        Assert.Equal(2, log.WarningCount);
        var header = Assert.Single(log.Lines, line => line.Text.Contains("build has cycle.ps1", StringComparison.Ordinal));
        Assert.Equal(LogSeverity.Normal, header.Severity);
        foreach (var line in new[] { "  Test stdout", "  Test stderr" })
        {
            var output = Assert.Single(log.Lines, entry => entry.Text == line);
            Assert.Equal(LogSeverity.Normal, output.Severity);
            Assert.Equal(LogSeverity.Normal, output.GroupSeverity);
        }
    }

    [Fact]
    public async Task RunnerCancelsBeforeLaunchingTheNextStep()
    {
        using var root = new WorkflowTestDirectory();
        var build = PowerShell(root.Path, "[Console]::WriteLine('Building product'); Start-Sleep -Seconds 30");
        var test = PowerShell(root.Path, "[Console]::WriteLine('Testing product')");
        var ready = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var runner = new BuildRunner();
        runner.RunStarted += run => run.Log.Changed += () =>
        {
            if (run.Log.Snapshot(1).Lines.SingleOrDefault()?.Text == "Building product")
            {
                ready.TrySetResult();
            }
        };
        var run = runner.Start(new BariBuildPlan([build, test]), "Cancel build", new BuildSettings());

        try
        {
            await ready.Task.WaitAsync(timeout);
            run.Stop();
            Assert.Equal(BuildOutcome.Canceled, (await run.Completion.WaitAsync(timeout)).Outcome);
            Assert.DoesNotContain(run.Log.Snapshot().Lines, line => line.Text == "Testing product");
        }
        finally
        {
            run.Stop();
            await run.Completion.WaitAsync(timeout);
        }
    }

    private static BariInvocation PowerShell(string directory, string command) =>
        new(PowerShellPath(), directory,
            ["-NoProfile", "-NonInteractive", "-EncodedCommand", Convert.ToBase64String(Encoding.Unicode.GetBytes(command))]);

    private static string PowerShellPath() =>
        ExternalTools.ResolveExecutable("pwsh") ??
        ExternalTools.ResolveExecutable("powershell.exe") ??
        throw new FileNotFoundException("PowerShell is required for build process integration tests.");
}
