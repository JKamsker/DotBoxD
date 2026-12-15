using System.Diagnostics;

namespace DotBoxD.Plugins.Kernel;

/// <summary>
/// Cumulative sandbox execution cost of one installed kernel since it was installed. <see cref="ExecutionTime"/>
/// is the wall-clock time spent inside sandbox execution, including the host bindings it called. A host samples it
/// periodically to attribute cost to the plugin that installed the kernel and to stop one that uses more than its
/// share; DotBoxD itself only bounds each single run through the sandbox policy.
/// </summary>
/// <param name="Executions">Completed sandbox runs, successful or not.</param>
/// <param name="Failures">Runs that ended in a sandbox error, including exhausted fuel or wall-time budgets.</param>
/// <param name="ExecutionTime">Total time spent in those runs.</param>
public readonly record struct KernelExecutionUsage(long Executions, long Failures, TimeSpan ExecutionTime);

public sealed partial class InstalledKernel
{
    private long _usageExecutions;
    private long _usageFailures;
    private long _usageTicks;

    /// <summary>The kernel's cumulative execution cost. Reading it is cheap and lock-free.</summary>
    public KernelExecutionUsage Usage
    {
        get
        {
            return new(
                Interlocked.Read(ref _usageExecutions),
                Interlocked.Read(ref _usageFailures),
                Stopwatch.GetElapsedTime(0, Interlocked.Read(ref _usageTicks)));
        }
    }

    private void RecordUsage(long startedTimestamp, bool succeeded)
    {
        Interlocked.Add(ref _usageTicks, Stopwatch.GetTimestamp() - startedTimestamp);
        Interlocked.Increment(ref _usageExecutions);
        if (!succeeded)
        {
            Interlocked.Increment(ref _usageFailures);
        }
    }
}
