using System.Diagnostics;
using System.Text;

namespace Barbarian.Core;

public sealed class BuildRunner
{
    private readonly object sync = new();
    private readonly Dictionary<string, TaskCompletionSource> maintenance = new(StringComparer.OrdinalIgnoreCase);
    private BuildRun? activeRun;
    private BuildRun? latestRun;

    public BuildRun? ActiveRun => Volatile.Read(ref activeRun);

    public BuildRun? LatestRun => Volatile.Read(ref latestRun);

    public bool MaintenanceActive
    {
        get
        {
            lock (sync)
            {
                return maintenance.Count != 0;
            }
        }
    }

    public event Action<BuildRun>? RunStarted;

    public event Action<BuildRun>? RunFinished;

    public BuildRun Start(BariInvocation invocation, string profileName, BuildSettings settings, string? branch = null)
        => Start(new BariBuildPlan([invocation]), profileName, settings, branch);

    public BuildRun Start(BariBuildPlan plan, string profileName, BuildSettings settings, string? branch = null, SuiteProduct? product = null)
    {
        var workingDirectory = NormalizePath(plan.WorkingDirectory);
        var snapshot = new BariBuildPlan(plan.Invocations.Select(step =>
            new BariInvocation(step.Executable, workingDirectory, step.Arguments)));
        BuildRun run;
        lock (sync)
        {
            if (activeRun is not null)
            {
                throw new InvalidOperationException("A bari operation is already running.");
            }

            if (maintenance.ContainsKey(workingDirectory))
            {
                throw new InvalidOperationException("Maintenance is running in this worktree.");
            }

            run = new BuildRun(new BuildContext(snapshot, profileName, settings, branch, DateTimeOffset.Now) { Product = product });
            Volatile.Write(ref latestRun, run);
            Volatile.Write(ref activeRun, run);
        }

        BuildEvents.Raise(RunStarted, run);
        _ = Task.Run(() => ExecuteAsync(run));
        return run;
    }

    public async Task RunMaintenanceAsync(string worktreeRoot, Action operation)
    {
        ArgumentNullException.ThrowIfNull(operation);
        var path = NormalizePath(worktreeRoot);
        var finished = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        lock (sync)
        {
            if (string.Equals(activeRun?.Context.Invocation.WorkingDirectory, path, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException("A bari operation is running in this worktree.");
            }
            if (!maintenance.TryAdd(path, finished))
            {
                throw new InvalidOperationException("Maintenance is already running in this worktree.");
            }
        }

        try
        {
            await Task.Run(operation).ConfigureAwait(false);
        }
        finally
        {
            lock (sync)
            {
                maintenance.Remove(path);
                finished.SetResult();
            }
        }
    }

    public Task WaitForMaintenanceAsync()
    {
        lock (sync)
        {
            return Task.WhenAll(maintenance.Values.Select(operation => operation.Task));
        }
    }

    private static string NormalizePath(string path) => Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));

    private async Task ExecuteAsync(BuildRun run)
    {
        string? error = null;
        int? exitCode = null;
        var stop = run.StopToken;
        try
        {
            var steps = run.Context.Plan.Invocations;
            foreach (var step in steps)
            {
                stop.ThrowIfCancellationRequested();
                exitCode = null;
                if (steps.Count > 1)
                {
                    run.Log.AppendStepHeader(FormatStepHeader(step));
                }

                exitCode = await ExecuteStepAsync(step, run.Log, stop).ConfigureAwait(false);
                if (exitCode != 0 || run.Log.HasFailureDiagnostic)
                {
                    break;
                }
            }
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested)
        {
        }
        catch (Exception exception)
        {
            error = exception.Message;
            run.Log.Append("Error: " + error);
        }

        var result = run.RecordResult(exitCode, error);
        lock (sync)
        {
            Volatile.Write(ref activeRun, null);
        }

        run.PublishResult(result);
        BuildEvents.Raise(RunFinished, run);
    }

    private static string FormatStepHeader(BariInvocation step)
    {
        try
        {
            return $"> {step.ToCmd()}";
        }
        catch (InvalidOperationException)
        {
            // Direct execution also supports arguments outside CMD's character and length limits.
            return $"> [PowerShell] {step.ToPowerShell()}";
        }
    }

    private static async Task<int> ExecuteStepAsync(BariInvocation step, BuildLog log, CancellationToken stop)
    {
        stop.ThrowIfCancellationRequested();
        using var process = new Process { StartInfo = step.CreateStartInfo() };
        if (!process.Start())
        {
            throw new InvalidOperationException("The bari process did not start.");
        }

        using var tree = BuildProcessTree.Attach(process);
        using var requestStop = stop.Register(tree.Stop);
        await Task.WhenAll(
            process.WaitForExitAsync(),
            DrainAsync(process.StandardOutput, log, isStandardError: false),
            DrainAsync(process.StandardError, log, isStandardError: true)).ConfigureAwait(false);
        return process.ExitCode;
    }

    private static async Task DrainAsync(StreamReader stream, BuildLog log, bool isStandardError)
    {
        var buffer = new char[4096];
        var line = new StringBuilder();
        var pendingCarriageReturn = false;
        int count;
        while ((count = await stream.ReadAsync(buffer.AsMemory()).ConfigureAwait(false)) != 0)
        {
            for (var index = 0; index < count; index++)
            {
                var character = buffer[index];
                if (pendingCarriageReturn)
                {
                    pendingCarriageReturn = false;
                    Flush(character == '\n' ? "\r\n" : "\r");
                    if (character == '\n')
                    {
                        continue;
                    }
                }

                switch (character)
                {
                    case '\r':
                        pendingCarriageReturn = true;
                        break;
                    case '\n':
                        Flush("\n");
                        break;
                    default:
                        line.Append(character);
                        break;
                }
            }
        }

        if (pendingCarriageReturn || line.Length != 0)
        {
            Flush(pendingCarriageReturn ? "\r" : "");
        }

        void Flush(string terminator)
        {
            log.Append(line.ToString(), terminator, isStandardError);
            line.Clear();
        }
    }
}
