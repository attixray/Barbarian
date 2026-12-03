using Avalonia.Controls;
using Barbarian.Core;

namespace Barbarian.Desktop;

internal sealed partial class DesktopUi
{
    internal string CommandLabel => Settings.CommandShell == CommandShell.PowerShell
        ? T("PowerShell command", "PowerShell-parancs")
        : T("CMD command", "CMD-parancs");

    private string CmdUnavailable => T(
        "CMD requires a valid executable path and a single line of at most 8,191 characters. Choose PowerShell in Settings for this command.",
        "A CMD-hez érvényes programútvonal és egyetlen, legfeljebb 8191 karakteres sor szükséges. Ehhez a parancshoz válassza a PowerShellt a Beállításokban.");

    private string? FormatCommand(BariBuildPlan plan) => Settings.CommandShell == CommandShell.PowerShell
        ? plan.ToPowerShell() : plan.TryGetCmd();

    internal string CommandPreview(BariBuildPlan plan) => FormatCommand(plan) ?? CmdUnavailable;

    internal Button CopyCommandButton(Window owner, Func<BariBuildPlan> getPlan)
    {
        var button = IconButton("Copy", CommandLabel);
        DescribeCommandCopy(button);
        button.Click += async (_, _) =>
        {
            if (FormatCommand(getPlan()) is { } command)
                await CopyText(owner, button, command);
            else
                await Notice(owner, CommandLabel, CmdUnavailable);
        };
        return button;
    }

    internal void DescribeCommandCopy(Button button, string? details = null)
    {
        var name = Settings.CommandShell == CommandShell.PowerShell
            ? T("Copy PowerShell command", "PowerShell-parancs másolása")
            : T("Copy CMD command", "CMD-parancs másolása");
        var help = T("Change the command format in Settings.", "A parancsformátum a Beállításokban váltható.");
        if (Settings.CommandShell == CommandShell.Cmd)
            help += "\n" + T("Paste at the Command Prompt in the worktree folder, with delayed expansion off.",
                "Illessze be a munkafa mappájában megnyitott Parancssorba, kikapcsolt késleltetett változófeloldással.");
        Describe(button, name, string.IsNullOrEmpty(details) ? help : $"{help}\n{details}");
    }
}
