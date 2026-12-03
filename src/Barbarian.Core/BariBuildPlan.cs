using System.Collections.ObjectModel;

namespace Barbarian.Core;

public sealed partial class BariBuildPlan
{
    public ReadOnlyCollection<BariInvocation> Invocations { get; }

    public string WorkingDirectory => Invocations[0].WorkingDirectory;

    public BariBuildPlan(IEnumerable<BariInvocation> invocations)
    {
        Invocations = Array.AsReadOnly(invocations.ToArray());
        if (Invocations.Count == 0 || Invocations.Any(step =>
                !string.Equals(step.WorkingDirectory, WorkingDirectory, StringComparison.OrdinalIgnoreCase)))
        {
            throw new ArgumentException("A build plan requires commands in one worktree.", nameof(invocations));
        }
    }
}
