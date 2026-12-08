using System.Diagnostics;
using Barbarian.Core;

namespace Barbarian.Tests;

public sealed class CommandCopyTests
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(20);
    private static string CmdPath => Path.Combine(Environment.SystemDirectory, "cmd.exe");
    private static string WindowsPowerShellPath =>
        Path.Combine(Environment.SystemDirectory, "WindowsPowerShell", "v1.0", "powershell.exe");

    [Fact]
    public async Task PastedCmdCommandPreservesTheExecutableAndArguments()
    {
        if (!OperatingSystem.IsWindows())
            return;

        using var directory = new WorkflowTestDirectory();
        var script = Path.Combine(directory.Path, "capture & (^) %BARBARIAN_COPY_ARGUMENT% !.ps1");
        await File.WriteAllTextAsync(script, "ConvertTo-Json -Compress @($args)");
        var invocation = new BariInvocation(WindowsPowerShellPath, directory.Path,
            ["-NoProfile", "-File", script, "", "with spaces", "Bob's trailing \\", "pipe | & < > ( ) ^ !",
                "quoted \"value\" | more", "%BARBARIAN_COPY_ARGUMENT%", "100% and %%"]);

        var runner = new BuildRunner();
        var direct = runner.Start(invocation, "Direct", new BuildSettings());
        Assert.Equal(BuildOutcome.Succeeded, (await direct.Completion.WaitAsync(Timeout)).Outcome);
        var pasted = await RunAsync(CmdStartInfo(directory.Path, invocation.ToCmd()));
        Assert.Equal(0, pasted.ExitCode);
        Assert.Equal(direct.Log.GetVisibleText().Trim(), pasted.Output.Trim());

        var alternateExecutable = Path.Combine(directory.Path, "CMD & (^) %BARBARIAN_COPY_ARGUMENT% !.exe");
        File.Copy(CmdPath, alternateExecutable);
        var executable = new BariInvocation(alternateExecutable, directory.Path, ["/D", "/C", "echo", "captured"]);
        var result = await RunAsync(CmdStartInfo(directory.Path, executable.ToCmd()));
        Assert.Equal(0, result.ExitCode);
        Assert.Equal("captured", result.Output.Trim());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task PastedBuildPlanRunsInOrderAndStopsAtAFailedCommand(bool firstSucceeds)
    {
        if (!OperatingSystem.IsWindows())
            return;

        using var directory = new WorkflowTestDirectory();
        var first = Path.Combine(directory.Path, "first step.ps1");
        var second = Path.Combine(directory.Path, "second step.ps1");
        var third = Path.Combine(directory.Path, "third step.ps1");
        await File.WriteAllTextAsync(first, $"[Console]::WriteLine('First'); exit {(firstSucceeds ? 0 : 7)}");
        await File.WriteAllTextAsync(second, "[Console]::WriteLine('Second'); exit 0");
        await File.WriteAllTextAsync(third, "[Console]::WriteLine('Third'); exit 0");
        var plan = new BariBuildPlan(new[] { first, second, third }.Select(script =>
            new BariInvocation(WindowsPowerShellPath, directory.Path, ["-NoProfile", "-File", script])));

        var powershell = new ProcessStartInfo(WindowsPowerShellPath) { WorkingDirectory = directory.Path };
        powershell.ArgumentList.Add("-NoProfile");
        powershell.ArgumentList.Add("-Command");
        powershell.ArgumentList.Add(plan.ToPowerShell());
        var cmdResult = await RunAsync(CmdStartInfo(directory.Path, plan.ToCmd()));
        var powershellResult = await RunAsync(powershell);

        Assert.Equal(firstSucceeds ? 0 : 7, cmdResult.ExitCode);
        var expected = firstSucceeds ? $"First{Environment.NewLine}Second{Environment.NewLine}Third" : "First";
        Assert.Equal(expected, cmdResult.Output.Trim());
        Assert.Equal(expected, powershellResult.Output.Trim());
    }

    [Fact]
    public void CmdCopyKeepsStandardCommandsReadableAndRejectsUnsupportedLengthsAndCharacters()
    {
        const string executable = @"C:\Program Files\Bari\bari.exe";
        var standard = new BariInvocation(executable, "", ["-v", "--target", "debug-x64", "build", "sp"]);
        Assert.Equal($"\"{executable}\" -v --target debug-x64 build sp", standard.ToCmd());
        var oversized = new BariInvocation(executable, "", [new string('a', 8192)]);
        Assert.Throws<InvalidOperationException>(oversized.ToCmd);
        Assert.Equal(standard.ToCmd(), new BariBuildPlan([standard]).TryGetCmd());
        Assert.Null(new BariBuildPlan([oversized]).TryGetCmd());
        var longStep = new BariInvocation(executable, "", [new string('a', 4100)]);
        Assert.Throws<InvalidOperationException>(new BariBuildPlan([longStep, longStep]).ToCmd);
        Assert.Throws<InvalidOperationException>(new BariInvocation(executable, "", ["multi\nline"]).ToCmd);
    }

    [Theory]
    [InlineData(CommandShell.Cmd)]
    [InlineData(CommandShell.PowerShell)]
    public async Task TerminalCommandRunsFromWorktreeWhenStartedInProductOutput(CommandShell shell)
    {
        if (!OperatingSystem.IsWindows())
            return;

        using var directory = new WorkflowTestDirectory();
        var worktree = Directory.CreateDirectory(Path.Combine(directory.Path, "work & 100%")).FullName;
        var output = Directory.CreateDirectory(Path.Combine(worktree, "target", "sp")).FullName;
        var invocation = new BariInvocation(CmdPath, worktree, ["/D", "/C", "cd"]);
        var line = new BariBuildPlan([invocation]).TerminalCommand(shell);
        Assert.NotNull(line);
        var info = shell == CommandShell.Cmd ? CmdStartInfo(output, line) : new ProcessStartInfo(WindowsPowerShellPath)
        {
            WorkingDirectory = output,
            ArgumentList = { "-NoProfile", "-Command", line }
        };
        info.Environment["BARBARIAN_WORKTREE"] = worktree;
        var result = await RunAsync(info);
        Assert.Equal(0, result.ExitCode);
        Assert.Equal(worktree, result.Output.Trim());

        var multiline = new BariInvocation(CmdPath, worktree, ["a\nb"]);
        Assert.Null(new BariBuildPlan([multiline]).TerminalCommand(shell));
    }

    private static ProcessStartInfo CmdStartInfo(string directory, string command)
    {
        var info = new ProcessStartInfo(CmdPath)
        {
            WorkingDirectory = directory,
            Arguments = $"/D /E:ON /V:OFF /S /C \"{command}\""
        };
        info.Environment["BARBARIAN_COPY_ARGUMENT"] = "unexpected expansion";
        info.Environment["CD"] = "shadowed directory";
        return info;
    }

    private static async Task<(int ExitCode, string Output)> RunAsync(ProcessStartInfo info)
    {
        info.CreateNoWindow = true;
        info.UseShellExecute = false;
        info.RedirectStandardOutput = true;
        info.RedirectStandardError = true;
        using var process = Process.Start(info) ?? throw new InvalidOperationException("The shell did not start.");
        var output = process.StandardOutput.ReadToEndAsync();
        var error = process.StandardError.ReadToEndAsync();
        await process.WaitForExitAsync().WaitAsync(Timeout);
        Assert.Empty(await error);
        return (process.ExitCode, await output);
    }
}
