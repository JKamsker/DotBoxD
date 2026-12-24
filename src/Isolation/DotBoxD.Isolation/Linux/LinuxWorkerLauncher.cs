using System.Diagnostics;
using System.IO.Pipes;
using Microsoft.Win32.SafeHandles;

namespace DotBoxD.Isolation;

/// <summary>Starts the wrapper and bubblewrap on a dedicated thread and confirms the sandbox exists.</summary>
internal static class LinuxWorkerLauncher
{
    // Inheritable descriptors exist only inside this lock, so a concurrent launch cannot inherit
    // another worker's filter, status pipe or mount descriptors.
    private static readonly Lock StartLock = new();
    private static readonly TimeSpan SandboxTimeout = TimeSpan.FromSeconds(10);

    public static Task<WorkerProcess> StartAsync(
        LinuxWorkerTools tools,
        WorkerLaunchRequest request,
        IsolationProfile profile,
        LinuxMountPlan mounts,
        LinuxCgroup? cgroup,
        CancellationToken cancellationToken)
    {
        // Linux parent-death signals follow the creating thread. A pool thread can retire while
        // its worker is still healthy, so keep the launching thread alive until bubblewrap exits.
        var started = new TaskCompletionSource<WorkerProcess>(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() => Supervise(tools, request, profile, mounts, cgroup, started, cancellationToken))
        {
            IsBackground = true,
            Name = "DotBoxD worker supervisor"
        };
        thread.Start();
        return started.Task;
    }

    private static void Supervise(
        LinuxWorkerTools tools,
        WorkerLaunchRequest request,
        IsolationProfile profile,
        LinuxMountPlan mounts,
        LinuxCgroup? cgroup,
        TaskCompletionSource<WorkerProcess> started,
        CancellationToken cancellationToken)
    {
        Process? launched = null;
        try
        {
            using var info = Start(tools, request, profile, mounts, cgroup, out var process);
            launched = process;
            ConfirmSandbox(process, info, started, cancellationToken);
            var worker = cgroup is null
                ? new WorkerProcess(process, profile.EffectiveMaxLifetime, LinuxWorkerAccounting.Sample)
                : new WorkerProcess(process, profile.EffectiveMaxLifetime, _ => cgroup.Sample(), null, null, null,
                    cgroup, terminateTree: () => Terminate(process, cgroup));
            if (!started.TrySetResult(worker))
            {
                // The caller already observed a timeout or cancellation.
                worker.DisposeAsync().AsTask().GetAwaiter().GetResult();
                return;
            }
        }
        catch (Exception ex)
        {
            if (launched is not null)
            {
                Terminate(launched, cgroup);
                launched.Dispose();
            }

            cgroup?.Dispose();
            started.TrySetException(ex is WorkerLaunchException or WorkerIsolationUnavailableException or OperationCanceledException
                ? ex
                : new WorkerLaunchException("Failed to supervise the isolated worker.", ex));
            return;
        }

        WaitThenRelease(launched, cgroup);
    }

    private static void WaitThenRelease(Process process, LinuxCgroup? cgroup)
    {
        try
        {
            process.WaitForExit();
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            // The owner disposed the process.
        }
        finally
        {
            // Remove the cgroup even when the host never disposes an exited worker.
            cgroup?.Dispose();
        }
    }

    private static AnonymousPipeServerStream Start(
        LinuxWorkerTools tools,
        WorkerLaunchRequest request,
        IsolationProfile profile,
        LinuxMountPlan mounts,
        LinuxCgroup? cgroup,
        out Process process)
    {
        lock (StartLock)
        {
            using var filter = LinuxWorkerFilter.Create();
            var info = new AnonymousPipeServerStream(PipeDirection.In, HandleInheritability.Inheritable);
            var inherited = new List<SafeFileHandle>(mounts.Mounts.Count);
            try
            {
                var descriptors = new List<(string, LinuxMount)>(mounts.Mounts.Count);
                foreach (var mount in mounts.Mounts)
                {
                    var copy = LinuxNative.DuplicateInheritable(mount.Handle);
                    inherited.Add(copy);
                    descriptors.Add((copy.DangerousGetHandle().ToInt32().ToString(System.Globalization.CultureInfo.InvariantCulture), mount));
                }

                var startInfo = LinuxWorkerCommand.Create(tools, request, profile,
                    new LinuxWorkerDescriptors(filter.GetClientHandleAsString(), info.GetClientHandleAsString(), descriptors),
                    cgroup?.ProcsPath);
                process = Process.Start(startInfo) ?? throw new WorkerLaunchException("bubblewrap did not start.");
                return info;
            }
            catch
            {
                info.Dispose();
                throw;
            }
            finally
            {
                filter.DisposeLocalCopyOfClientHandle();
                info.DisposeLocalCopyOfClientHandle();
                foreach (var handle in inherited)
                    handle.Dispose();
            }
        }
    }

    /// <summary>
    /// Bubblewrap reports the sandbox child on its status descriptor once the namespaces exist.
    /// End of stream without that report means the wrapper or namespace setup failed. On timeout the
    /// caller is released at once, because a process started concurrently elsewhere in the host may
    /// have inherited the status pipe and could delay end of stream.
    /// </summary>
    private static void ConfirmSandbox(Process process, AnonymousPipeServerStream info,
        TaskCompletionSource<WorkerProcess> started, CancellationToken cancellationToken)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(SandboxTimeout);
        using var stop = timeout.Token.Register(() =>
        {
            TryKill(process);
            started.TrySetException(cancellationToken.IsCancellationRequested
                ? new OperationCanceledException(cancellationToken)
                : new WorkerIsolationUnavailableException("bubblewrap did not report the worker sandbox in time."));
        });
        using var reader = new StreamReader(info);
        var reported = false;
        while (reader.ReadLine() is { } line && line != "}")
        {
            reported |= line.Contains("\"child-pid\"", StringComparison.Ordinal);
        }

        cancellationToken.ThrowIfCancellationRequested();
        if (reported && !timeout.IsCancellationRequested)
        {
            return;
        }

        var exitCode = process.WaitForExit(TimeSpan.FromSeconds(5)) ? process.ExitCode : -1;
        throw new WorkerIsolationUnavailableException(exitCode == LinuxWorkerCommand.CgroupJoinFailed
            ? "The worker could not join its cgroup. The host process must run inside the delegated cgroup subtree."
            : $"bubblewrap could not create the worker sandbox (exit code {exitCode}). " +
              "Check that unprivileged user namespaces are available.");
    }

    private static void Terminate(Process process, LinuxCgroup? cgroup)
    {
        cgroup?.Kill();
        TryKill(process);
    }

    private static void TryKill(Process process)
    {
        try
        {
            // No HasExited check first: reading it here would race the thread that reads the worker's exit code
            // (see WorkerProcess), and killing an exited process is a no-op.
            process.Kill(entireProcessTree: true);
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception or NotSupportedException)
        {
            // The process exited or was disposed concurrently.
        }
    }
}
