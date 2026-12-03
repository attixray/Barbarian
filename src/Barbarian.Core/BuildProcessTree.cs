using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace Barbarian.Core;

internal sealed class BuildProcessTree : IDisposable
{
    private readonly Process process;
    private readonly SafeFileHandle? job;

    private BuildProcessTree(Process process, SafeFileHandle? job)
    {
        this.process = process;
        this.job = job;
    }

    public static BuildProcessTree Attach(Process process)
    {
        if (!OperatingSystem.IsWindows())
        {
            return new BuildProcessTree(process, null);
        }

        var job = CreateJobObject(0, 0);
        try
        {
            if (!job.IsInvalid && AssignProcessToJobObject(job, process.SafeHandle) != 0)
            {
                return new BuildProcessTree(process, job);
            }
        }
        catch (InvalidOperationException)
        {
        }

        job.Dispose();
        return new BuildProcessTree(process, null);
    }

    public void Stop()
    {
        if (job is not null && TerminateJobObject(job, 1) != 0)
        {
            return;
        }

        try
        {
            process.Kill(entireProcessTree: true);
        }
        catch (Exception exception) when (exception is InvalidOperationException or Win32Exception or AggregateException)
        {
            Trace.TraceWarning(exception.ToString());
        }
    }

    public void Dispose() => job?.Dispose();

    [DllImport("kernel32.dll", EntryPoint = "CreateJobObjectW", SetLastError = true)]
    private static extern SafeFileHandle CreateJobObject(nint attributes, nint name);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern int AssignProcessToJobObject(SafeFileHandle job, SafeProcessHandle process);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern int TerminateJobObject(SafeFileHandle job, uint exitCode);
}
