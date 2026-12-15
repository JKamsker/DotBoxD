using System.Diagnostics;
using System.Globalization;

namespace DotBoxD.Isolation;

internal static class LinuxWorkerAccounting
{
    // bubblewrap's monitor and namespace init are single threaded. The filter allows
    // runtime threads in the payload, but no additional child processes.
    internal static WorkerResourceUsage? Sample(Process monitor)
    {
        try
        {
            if (monitor.HasExited)
                return null;

            var usage = ReadTree(monitor, 0);
            return monitor.HasExited ? null : usage;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or
            InvalidOperationException or ArgumentException or System.ComponentModel.Win32Exception)
        {
            // A process exited mid-sample or procfs is unavailable.
            return null;
        }
    }

    private static WorkerResourceUsage? ReadTree(Process process, int depth)
    {
        if (depth > 3)
            return null;

        var id = process.Id;
        var path = FormattableString.Invariant($"/proc/{id}/task/{id}/children");
        var children = File.ReadAllText(path);
        process.Refresh();
        var cpu = process.TotalProcessorTime;
        var bytes = process.WorkingSet64;
        var count = 1;
        foreach (var value in children.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            if (!int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var childId))
                return null;

            using var child = Process.GetProcessById(childId);
            if (ReadTree(child, depth + 1) is not { } sample)
                return null;

            cpu += sample.CpuTime;
            bytes += sample.ResidentBytes;
            count += sample.ProcessCount;
        }

        // Discard a sample if a descendant exited or was replaced during the walk.
        return string.Equals(children, File.ReadAllText(path), StringComparison.Ordinal)
            ? new WorkerResourceUsage(cpu, bytes, count)
            : null;
    }
}
