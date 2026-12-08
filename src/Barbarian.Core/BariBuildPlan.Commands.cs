using System.Text;

namespace Barbarian.Core;

public sealed partial class BariBuildPlan
{
    public string ToPowerShell()
    {
        var command = new StringBuilder(Invocations[0].ToPowerShell());
        foreach (var invocation in Invocations.Skip(1))
        {
            command.Append("; if ($?) { ").Append(invocation.ToPowerShell());
        }

        for (var index = 1; index < Invocations.Count; index++)
        {
            command.Append(" }");
        }

        return command.ToString();
    }

    public string? TerminalCommand(CommandShell shell)
    {
        // The interactive shell starts in target/<product>, but bari reads suite.yaml from its current directory.
        var command = shell == CommandShell.PowerShell
            ? "Set-Location -LiteralPath $env:BARBARIAN_WORKTREE -ErrorAction Stop; " + ToPowerShell()
            : TryGetCmd() is { } cmd ? "pushd \"%BARBARIAN_WORKTREE%\" && " + cmd : null;
        if (command is null || command.Any(char.IsControl))
            return null;
        return command.Length <= (shell == CommandShell.Cmd ? 8191 : 32766) ? command : null;
    }

    public string? TryGetCmd()
    {
        try
        {
            return ToCmd();
        }
        catch (InvalidOperationException)
        {
            return null;
        }
    }

    public string ToCmd() => BariInvocation.CheckCmdLength(
        string.Join(" && ", Invocations.Select(invocation => invocation.ToCmd())));
}
