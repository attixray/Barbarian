using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Text;
using System.Text.RegularExpressions;

namespace Barbarian.Core;

public sealed partial class BariInvocation
{
    public string Executable { get; }

    public string WorkingDirectory { get; }

    public ReadOnlyCollection<string> Arguments { get; }

    public BariInvocation(string executable, string workingDirectory, IEnumerable<string> arguments)
    {
        Executable = executable;
        WorkingDirectory = workingDirectory;
        Arguments = Array.AsReadOnly(arguments.ToArray());
    }

    public static BariInvocation Create(string bariPath, string worktree, BuildSettings settings)
        => CreateStep(ResolveExecutable(bariPath), worktree, settings, CommandName(settings.Operation));

    public static BariBuildPlan CreatePlan(string bariPath, string worktree, BuildSettings settings)
    {
        var executable = ResolveExecutable(bariPath);
        var pack = settings.Operation == BariOperation.Pack;
        var operation = pack ? BariOperation.Rebuild : settings.Operation;
        var command = CommandName(operation);
        BariInvocation Step(string name) => CreateStep(executable, worktree, settings, name);

        if (!BuildSettings.IsRunMode(settings.Operation))
        {
            return new BariBuildPlan([Step(command)]);
        }

        var steps = new List<BariInvocation>();
        // An sp-all test run needs a generated solution after cleanup and before the build.
        if (settings.RunTestsAfterBuild && settings.Product?.Trim() == "sp-all")
        {
            if (operation == BariOperation.Rebuild)
            {
                steps.Add(Step("clean"));
            }

            steps.Add(Step("vs"));
            command = "build";
        }

        steps.Add(Step(command));
        if (settings.RunTestsAfterBuild)
        {
            steps.Add(Step("test"));
        }

        if (pack)
        {
            steps.Add(Step("pack"));
        }

        return new BariBuildPlan(steps);
    }

    private static string ResolveExecutable(string bariPath) => ExternalTools.ResolveBariPath(bariPath) ??
        (string.IsNullOrWhiteSpace(bariPath) ? "bari.exe" : Environment.ExpandEnvironmentVariables(bariPath.Trim()));

    private static string CommandName(BariOperation operation) => operation switch
    {
        BariOperation.Build => "build",
        BariOperation.Rebuild => "rebuild",
        BariOperation.Clean => "clean",
        BariOperation.GenerateSolution => "vs",
        BariOperation.Pack => throw new InvalidOperationException("Pack requires a multi-step build plan."),
        _ => throw new ArgumentOutOfRangeException(nameof(operation))
    };

    private static BariInvocation CreateStep(string executable, string worktree, BuildSettings settings, string command)
    {
        var arguments = new List<string>();
        switch (settings.Logging)
        {
            case BariLogging.Verbose:
                arguments.Add("-v");
                break;
            case BariLogging.Quiet:
                arguments.Add("-q");
                break;
        }

        if (!string.IsNullOrWhiteSpace(settings.Goal))
        {
            arguments.Add("--target");
            arguments.Add(settings.Goal.Trim());
        }

        arguments.Add(command);

        if (command is "rebuild" or "clean")
        {
            if (settings.SoftClean)
            {
                arguments.Add("--soft-clean");
            }
            if (settings.KeepReferences)
            {
                arguments.Add("--keep-references");
            }
        }

        if (settings.Operation == BariOperation.GenerateSolution && settings.OpenSolution)
        {
            arguments.Add("--open");
        }

        if (command != "clean" && !string.IsNullOrWhiteSpace(settings.Product))
        {
            arguments.Add(settings.Product.Trim());
        }

        return new BariInvocation(executable, worktree, arguments);
    }

    public string ToPowerShell()
    {
        var command = new StringBuilder("& ").Append(Quote(Executable));
        foreach (var argument in Arguments)
        {
            command.Append(' ').Append(SafeArgument().IsMatch(argument) ? argument : Quote(argument));
        }

        return command.ToString();
    }

    public string ToCmd()
    {
        if (Executable.Length == 0 || Executable.Contains('"') ||
            HasCommandControlCharacter(Executable) || Arguments.Any(HasCommandControlCharacter))
        {
            throw new InvalidOperationException("The invocation contains characters that cannot be pasted into Command Prompt.");
        }

        var command = new StringBuilder().Append('"').Append(Executable).Append('"');
        foreach (var argument in Arguments)
        {
            command.Append(' ').Append(SafeArgument().IsMatch(argument) ? argument : QuoteCmdArgument(argument));
        }

        // At an interactive prompt, an empty substring expansion separates each literal percent
        // from the following text. CMD does not scan the result for further expansions.
        return CheckCmdLength(command.ToString().Replace("%", "%%CD:~0,0%", StringComparison.Ordinal));
    }

    internal static string CheckCmdLength(string command) => command.Length <= 8191
        ? command
        : throw new InvalidOperationException("The command exceeds Command Prompt's 8,191-character limit.");

    private static bool HasCommandControlCharacter(string value) =>
        value.Any(character => char.IsControl(character) && character != '\t');

    private static string QuoteCmdArgument(string argument)
    {
        var quoted = new StringBuilder().Append('"');
        var backslashes = 0;
        foreach (var character in argument)
        {
            if (character == '\\')
            {
                backslashes++;
                continue;
            }

            // Windows native argument parsing gives backslashes before a quote special meaning.
            quoted.Append('\\', character == '"' ? 2 * backslashes + 1 : backslashes).Append(character);
            backslashes = 0;
        }

        quoted.Append('\\', 2 * backslashes).Append('"');
        if (!argument.Contains('"'))
        {
            return quoted.ToString();
        }

        // When an argument contains a literal quote, let the native program see every quote
        // without using any of them to change CMD's quoting state.
        var escaped = new StringBuilder();
        foreach (var character in quoted.ToString())
        {
            if (character is '"' or '^' or '&' or '|' or '<' or '>' or '(' or ')')
            {
                escaped.Append('^');
            }

            escaped.Append(character);
        }

        return escaped.ToString();
    }

    internal ProcessStartInfo CreateStartInfo()
    {
        var startInfo = new ProcessStartInfo(Executable)
        {
            WorkingDirectory = WorkingDirectory,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
            CreateNoWindow = true
        };

        foreach (var argument in Arguments)
        {
            startInfo.ArgumentList.Add(argument);
        }

        return startInfo;
    }

    private static string Quote(string value) => "'" + value.Replace("'", "''", StringComparison.Ordinal) + "'";

    [GeneratedRegex(@"\A[a-zA-Z0-9_][a-zA-Z0-9_.-]*\z|\A-[a-zA-Z-][a-zA-Z0-9_.-]*\z", RegexOptions.CultureInvariant)]
    private static partial Regex SafeArgument();
}
