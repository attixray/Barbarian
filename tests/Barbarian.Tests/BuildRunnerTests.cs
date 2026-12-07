using System.Diagnostics;
using System.Text;
using Barbarian.Core;

namespace Barbarian.Tests;

public sealed class BuildRunnerTests
{
    private static readonly TimeSpan timeout = TimeSpan.FromSeconds(20);

    [Fact]
    public async Task PastedPowerShellInvocationPassesTheSameArgumentsAsDirectExecution()
    {
        using var directory = new WorkflowTestDirectory();
        var script = Path.Combine(directory.Path, "Bob's captured arguments.ps1");
        await File.WriteAllTextAsync(script, "ConvertTo-Json -Compress @($args)");
        var invocation = new BariInvocation(PowerShellPath(), directory.Path,
            ["-NoProfile", "-File", script, "with spaces", "Bob's argument", "two & three"]);
        var pasted = PowerShell(directory.Path, invocation.ToPowerShell());
        var runner = new BuildRunner();
        var directRun = runner.Start(invocation, "Direct", new BuildSettings());
        Assert.Equal(BuildOutcome.Succeeded, (await directRun.Completion.WaitAsync(timeout)).Outcome);
        var pastedRun = runner.Start(pasted, "Pasted", new BuildSettings());
        Assert.Equal(BuildOutcome.Succeeded, (await pastedRun.Completion.WaitAsync(timeout)).Outcome);
        Assert.Equal(directRun.Log.GetVisibleText(), pastedRun.Log.GetVisibleText());
        Assert.Contains("Bob's argument", directRun.Log.GetVisibleText(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task SequentialRunsRetainTheirContextAndReportIndependentTerminalResults()
    {
        using var checkout = new WorkflowTestDirectory();
        using var otherCheckout = new WorkflowTestDirectory();
        var runner = new BuildRunner();
        var finished = new TaskCompletionSource<BuildRun>(TaskCreationOptions.RunContinuationsAsynchronously);
        runner.RunFinished += run => finished.TrySetResult(run);

        var first = runner.Start(PowerShell(checkout.Path,
            "[Console]::Out.WriteLine('Warning: NaviCube'); [Console]::Out.WriteLine('Hints:'); " +
            "[Console]::Out.WriteLine('    Indented hint'); [Console]::Error.WriteLine('Routine stderr'); " +
            "[Console]::Out.Write('Build completed.'); exit 0"),
            "First", new BuildSettings { Product = "sp", Goal = "debug-x64" }, "topic/one");
        var firstResult = await first.Completion.WaitAsync(timeout);
        Assert.Equal(BuildOutcome.Succeeded, firstResult.Outcome);
        Assert.Equal(0, firstResult.ExitCode);
        Assert.Same(first, await finished.Task.WaitAsync(timeout));
        Assert.Contains("Routine stderr", first.Log.GetVisibleText(), StringComparison.Ordinal);
        Assert.Contains("Build completed.", first.Log.GetVisibleText(), StringComparison.Ordinal);
        Assert.Equal(1, first.Log.Snapshot().WarningCount);

        var second = runner.Start(PowerShell(otherCheckout.Path, "[Console]::Out.WriteLine('Module A has cycle'); exit 0"),
            "Second", new BuildSettings { Product = "sp", Goal = "release-x64" }, "topic/two");
        var secondResult = await second.Completion.WaitAsync(timeout);
        Assert.NotEqual(first.Id, second.Id);
        Assert.Equal(checkout.Path, first.Context.Invocation.WorkingDirectory);
        Assert.Equal("topic/one", first.Context.Branch);
        Assert.Equal(otherCheckout.Path, second.Context.Invocation.WorkingDirectory);
        Assert.Equal(BuildOutcome.Failed, secondResult.Outcome);
        Assert.Equal(0, secondResult.ExitCode);
        Assert.Equal(1, second.Log.Snapshot().ErrorCount);
        Assert.Null(runner.ActiveRun);
    }

    [Fact]
    public async Task CompletedRunResolvesNewProductInItsOwnCheckout()
    {
        using var checkout = new WorkflowTestDirectory();
        var product = new SuiteProduct("sp", ["SmartProfile"]);
        var settings = new BuildSettings { Product = product.Name };
        var invocation = PowerShell(checkout.Path,
            "New-Item -ItemType Directory 'target/sp'; New-Item -ItemType File 'target/sp/SmartProfile.exe'");
        var runner = new BuildRunner();
        Assert.Equal(LaunchIssue.FileMissing, ExternalTools.ResolveProduct(checkout.Path, settings, product).Issue);
        var run = runner.Start(new BariBuildPlan([invocation]), "Profile", settings, product: product);
        Assert.Equal(BuildOutcome.Succeeded, (await run.Completion.WaitAsync(timeout)).Outcome);

        Assert.True(run.Context.BuildsProduct);
        var target = run.Context.ResolveProduct();
        Assert.True(target.IsAvailable);
        Assert.Equal(Path.Combine(checkout.Path, "target", "sp", "SmartProfile.exe"), target.Path);
        File.Delete(target.Path!);
        Assert.Equal(LaunchIssue.FileMissing, run.Context.ResolveProduct().Issue);
    }

    [Fact]
    public async Task StopTerminatesChildWorkAndBlocksConflictingOperationsDuringTheRun()
    {
        using var checkout = new WorkflowTestDirectory();
        var runner = new BuildRunner();
        var ready = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
        var childShell = Path.GetFileName(PowerShellPath());
        var windowStyle = OperatingSystem.IsWindows() ? "-WindowStyle Hidden " : "";
        var command = PowerShell(checkout.Path,
            $"$child = Start-Process -FilePath (Join-Path $PSHOME '{childShell}') {windowStyle}" +
            "-ArgumentList '-NoProfile -NonInteractive -Command Start-Sleep(60)' -PassThru; " +
            "[Console]::WriteLine('Child: ' + $child.Id); Wait-Process -Id $child.Id");

        runner.RunStarted += run => run.Log.Changed += () =>
        {
            var line = run.Log.Snapshot(1).Lines.SingleOrDefault()?.Text;
            if (line?.StartsWith("Child: ", StringComparison.Ordinal) == true && int.TryParse(line.AsSpan(7), out var id))
            {
                ready.TrySetResult(id);
            }
        };

        var running = runner.Start(command, "Long run", new BuildSettings());
        try
        {
            var childId = await ready.Task.WaitAsync(timeout);
            using var child = Process.GetProcessById(childId);
            Assert.False(child.HasExited);
            Assert.Throws<InvalidOperationException>(() => runner.Start(command, "Conflict", new BuildSettings()));
            await Assert.ThrowsAsync<InvalidOperationException>(() => runner.RunMaintenanceAsync(checkout.Path, () => { }));
            running.Stop();
            Assert.Equal(BuildOutcome.Canceled, (await running.Completion.WaitAsync(timeout)).Outcome);
            await child.WaitForExitAsync().WaitAsync(timeout);
            Assert.Null(runner.ActiveRun);
        }
        finally
        {
            running.Stop();
            await running.Completion.WaitAsync(timeout);
        }
    }

    [Fact]
    public async Task MaintenanceBlocksOnlyItsWorktreeAndReleasesItAfterFailure()
    {
        using var checkout = new WorkflowTestDirectory();
        using var otherCheckout = new WorkflowTestDirectory();
        var runner = new BuildRunner();
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var blockedInvocation = new BariInvocation(Path.Combine(checkout.Path, "nonexistent-bari.exe"), checkout.Path, []);
        var maintenance = runner.RunMaintenanceAsync(checkout.Path, () =>
        {
            entered.SetResult();
            release.Task.GetAwaiter().GetResult();
            throw new IOException("Controlled cleanup failure");
        });
        try
        {
            await entered.Task.WaitAsync(timeout);
            Assert.True(runner.MaintenanceActive);
            Assert.False(runner.WaitForMaintenanceAsync().IsCompleted);
            Assert.Throws<InvalidOperationException>(() => runner.Start(blockedInvocation, "Blocked", new BuildSettings()));
            var independent = runner.Start(PowerShell(otherCheckout.Path, "exit 4"), "Other", new BuildSettings());
            var independentResult = await independent.Completion.WaitAsync(timeout);
            Assert.Equal(4, independentResult.ExitCode);
            Assert.Equal(BuildOutcome.Failed, independentResult.Outcome);
        }
        finally
        {
            release.SetResult();
            await Assert.ThrowsAsync<IOException>(() => maintenance.WaitAsync(timeout));
        }

        Assert.False(runner.MaintenanceActive);
        await runner.WaitForMaintenanceAsync().WaitAsync(timeout);
        var reattempt = runner.Start(blockedInvocation, "Released", new BuildSettings());
        var result = await reattempt.Completion.WaitAsync(timeout);
        Assert.Equal(BuildOutcome.Failed, result.Outcome);
        Assert.Null(result.ExitCode);
        Assert.NotNull(result.Error);
        Assert.Equal(1, reattempt.Log.Snapshot().ErrorCount);
    }

    private static BariInvocation PowerShell(string directory, string command) =>
        new(PowerShellPath(), directory, ["-NoProfile", "-NonInteractive", "-EncodedCommand", Convert.ToBase64String(Encoding.Unicode.GetBytes(command))]);

    private static string PowerShellPath() =>
        ExternalTools.ResolveExecutable("pwsh") ??
        ExternalTools.ResolveExecutable("powershell.exe") ??
        throw new FileNotFoundException("PowerShell is required for build process integration tests.");
}
