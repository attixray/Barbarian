using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using Barbarian.Core;

namespace Barbarian.Desktop;

internal static class ProfileTerminal
{
    internal const string HelperSwitch = "--open-profile-terminal";
    private const string InputVariable = "BARBARIAN_PENDING_COMMAND";

    internal static void Open(CommandShell shell, string command, string outputDirectory, string worktree)
    {
        var executable = Environment.ProcessPath ?? throw new InvalidOperationException("Cannot locate Barbarian.");
        var start = new ProcessStartInfo(executable) { WorkingDirectory = outputDirectory, CreateNoWindow = true };
        if (Path.GetFileNameWithoutExtension(executable).Equals("dotnet", StringComparison.OrdinalIgnoreCase))
            start.ArgumentList.Add(typeof(ProfileTerminal).Assembly.Location);
        start.ArgumentList.Add(HelperSwitch);
        start.ArgumentList.Add(shell == CommandShell.Cmd ? "cmd" : "powershell");
        start.Environment[InputVariable] = command;
        start.Environment["BARBARIAN_WORKTREE"] = worktree;
        using var helper = Process.Start(start) ?? throw new InvalidOperationException("Cannot start the terminal.");
        helper.WaitForExit();
        if (helper.ExitCode != 0)
            throw new Win32Exception(helper.ExitCode);
    }

    // Only the short-lived helper has a console. Its shell inherits that console and the editable input.
    internal static int StartShell(bool cmd)
    {
        var line = Environment.GetEnvironmentVariable(InputVariable);
        if (string.IsNullOrEmpty(line) || line.Any(char.IsControl))
            return 87; // ERROR_INVALID_PARAMETER
        Environment.SetEnvironmentVariable(InputVariable, null);
        if (!AllocConsole())
            return Marshal.GetLastWin32Error();

        var input = line.Select(c => new InputRecord { Type = 1, KeyDown = 1, Repeat = 1, Character = c }).ToArray();
        if (!WriteConsoleInputW(GetStdHandle(-10), input, input.Length, out var written))
            return Marshal.GetLastWin32Error();
        if (written != input.Length)
            return 29; // ERROR_WRITE_FAULT

        var path = Path.Combine(Environment.SystemDirectory, cmd ? "cmd.exe" : @"WindowsPowerShell\v1.0\powershell.exe");
        var start = new ProcessStartInfo(path, cmd ? "/D /E:ON /V:OFF" : "-NoLogo -NoProfile");
        if (!cmd)
        {
            // PowerShell tracks its provider location separately from the native process directory.
            // Keep the native directory outside target so an eventual rebuild can remove the outputs.
            start.WorkingDirectory = Environment.GetEnvironmentVariable("BARBARIAN_WORKTREE") ?? Environment.SystemDirectory;
            start.Environment["BARBARIAN_OUTPUT"] = Environment.CurrentDirectory;
            start.Arguments += " -NoExit -Command Set-Location -LiteralPath $env:BARBARIAN_OUTPUT";
        }
        else if (Environment.CurrentDirectory.StartsWith(@"\\", StringComparison.Ordinal))
        {
            start.Environment["BARBARIAN_OUTPUT"] = Environment.CurrentDirectory;
            start.WorkingDirectory = Environment.SystemDirectory;
            start.Arguments += " /K pushd \"%BARBARIAN_OUTPUT%\"";
        }
        try
        {
            using var shell = Process.Start(start);
            return shell is null ? 2 : 0;
        }
        catch (Win32Exception error)
        {
            return error.NativeErrorCode;
        }
    }

    // INPUT_RECORD with its KEY_EVENT_RECORD union member, in the Windows ABI layout.
    [StructLayout(LayoutKind.Explicit, Size = 20)]
    private struct InputRecord
    {
        [FieldOffset(0)] public ushort Type;
        [FieldOffset(4)] public int KeyDown;
        [FieldOffset(8)] public ushort Repeat;
        [FieldOffset(14)] public ushort Character;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool AllocConsole();

    [DllImport("kernel32.dll")]
    private static extern nint GetStdHandle(int handle);

    [DllImport("kernel32.dll", ExactSpelling = true, SetLastError = true)]
    private static extern bool WriteConsoleInputW(nint handle, InputRecord[] records, int count, out int written);
}
