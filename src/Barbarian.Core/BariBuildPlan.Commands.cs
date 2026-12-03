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
