using System.Diagnostics;

namespace Barbarian.Core;

public enum BuildOutcome { Running, Succeeded, Failed, Canceled }

public sealed record BuildContext(BariBuildPlan Plan, string ProfileName, BuildSettings Settings, string? Branch, DateTimeOffset StartedAt)
{
    public SuiteProduct? Product { get; init; }

    public bool BuildsProduct => Settings.Operation is BariOperation.Build or BariOperation.Rebuild or BariOperation.Pack;

    public LaunchTarget ResolveProduct() => ExternalTools.ResolveProduct(Plan.WorkingDirectory, Settings, Product);

    public BariInvocation Invocation => Plan.Invocations[0];
}

public sealed record BuildResult(BuildOutcome Outcome, int? ExitCode, TimeSpan Elapsed, string? Error);

public sealed class BuildRun
{
    private readonly object sync = new();
    private readonly CancellationTokenSource stop = new();
    private readonly Stopwatch clock = Stopwatch.StartNew();
    private readonly TaskCompletionSource<BuildResult> completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private BuildResult? result;

    public Guid Id { get; } = Guid.NewGuid();

    public BuildContext Context { get; }

    public bool LaunchWhenFinished { get; set; }

    public BuildLog Log { get; } = new();

    public Task<BuildResult> Completion => completion.Task;

    public BuildOutcome Outcome => Volatile.Read(ref result)?.Outcome ?? BuildOutcome.Running;

    public int? ExitCode => Volatile.Read(ref result)?.ExitCode;

    public TimeSpan Elapsed => Volatile.Read(ref result)?.Elapsed ?? clock.Elapsed;

    internal CancellationToken StopToken => stop.Token;

    internal BuildRun(BuildContext context)
    {
        Context = context;
    }

    public void Stop()
    {
        lock (sync)
        {
            if (result is null)
            {
                _ = stop.CancelAsync();
            }
        }
    }

    internal BuildResult RecordResult(int? exitCode, string? error)
    {
        lock (sync)
        {
            clock.Stop();
            var outcome = stop.IsCancellationRequested ? BuildOutcome.Canceled :
                exitCode == 0 && error is null && !Log.HasFailureDiagnostic ? BuildOutcome.Succeeded : BuildOutcome.Failed;
            var completed = new BuildResult(outcome, exitCode, clock.Elapsed, error);
            Volatile.Write(ref result, completed);
            stop.Dispose();
            return completed;
        }
    }

    internal void PublishResult(BuildResult completed) => completion.SetResult(completed);
}
