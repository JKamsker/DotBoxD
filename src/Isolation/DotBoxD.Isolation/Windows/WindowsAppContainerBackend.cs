using System.Diagnostics;
using System.IO.Pipes;
using System.Runtime.Versioning;

namespace DotBoxD.Isolation;

/// <summary>
/// Windows backend: a Less Privileged AppContainer (by default) with ACL leases, an inherited-handle
/// allowlist, a private desktop, a Job Object for process, memory, CPU and UI limits, and (for a
/// zero <see cref="IsolationProfile.MaxScratchBytes"/>) a read-only AppContainer data folder.
/// </summary>
[SupportedOSPlatform("windows10.0.16299")]
public sealed class WindowsAppContainerBackend : IWorkerIsolationBackend
{
    /// <summary>Uses the strictest defaults of <see cref="WindowsAppContainerOptions"/>.</summary>
    public WindowsAppContainerBackend()
        : this(new WindowsAppContainerOptions())
    {
    }

    public WindowsAppContainerBackend(WindowsAppContainerOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentOutOfRangeException.ThrowIfLessThan(options.MaxTreeEntries, 1, nameof(options));
        Options = options;
    }

    public WindowsAppContainerOptions Options { get; }

    /// <summary>
    /// Windows workers always run without network capabilities, so network access cannot be opted into, and a
    /// positive <see cref="IsolationProfile.MaxScratchBytes"/> cannot be enforced (only 0 can).
    /// </summary>
    public bool IsSupported(IsolationProfile profile)
        => OperatingSystem.IsWindowsVersionAtLeast(10, 0, 16299) &&
           profile is { RequireNetworkIsolation: true, MaxScratchBytes: not > 0 };

    public ValueTask<WorkerProcess> LaunchAsync(
        WorkerLaunchRequest request,
        IsolationProfile profile,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(profile);
        cancellationToken.ThrowIfCancellationRequested();
        if (!profile.RequireNetworkIsolation)
        {
            throw new WorkerIsolationUnavailableException(
                "The Windows AppContainer backend always isolates the network; RequireNetworkIsolation=false is not supported.");
        }

        if (profile.MaxScratchBytes > 0)
        {
            throw new WorkerIsolationUnavailableException(WindowsLaunchValidation.PositiveScratchCapMessage);
        }

        if (!IsSupported(profile))
        {
            throw new WorkerIsolationUnavailableException("Windows AppContainer isolation is unavailable.");
        }

        var executable = WindowsLaunchValidation.Validate(request, profile);
        return new ValueTask<WorkerProcess>(LaunchCore(request, profile, executable, cancellationToken));
    }

    /// <summary>
    /// Removes AppContainer profiles, ACL grants and worker-created AppContainer entries left
    /// behind by hosts that crashed or whose cleanup failed. Uses the lease journals in
    /// <see cref="WindowsAppContainerOptions.StateDirectory"/> and the per-user AppContainer
    /// registry mappings. Leases owned by running processes are left untouched.
    /// </summary>
    public WindowsOrphanCleanupResult RemoveOrphanedResources()
        => WindowsOrphanCleanup.Run(Options);

    private WorkerProcess LaunchCore(
        WorkerLaunchRequest request,
        IsolationProfile profile,
        string executable,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var stateDirectory = Options.EffectiveStateDirectory;
        var name = WindowsLeaseOwner.NewProfileName();
        WindowsLeaseJournal? journal = null;
        WindowsAppContainerProfile appContainer;
        try
        {
            // The journal exists before the profile, so a crash at any later point is recoverable.
            journal = WindowsLeaseJournal.Begin(stateDirectory, name, WindowsAppContainerProfile.DeriveSid(name));
            appContainer = WindowsAppContainerProfile.Create(name);
        }
        catch
        {
            journal?.Complete();
            WindowsLeaseOwner.ReleaseProfileName(name);
            throw;
        }

        WindowsAclLease? acls = null;
        WindowsJobObject? job = null;
        WindowsDesktop? desktop = null;
        WindowsCapabilitySet? capabilities = null;
        AnonymousPipeServerStream? standardInput = null;
        AnonymousPipeServerStream? standardOutput = null;
        AnonymousPipeServerStream? standardError = null;
        WindowsWorkerResources? resources = null;
        var transferred = false;
        try
        {
            var context = new WindowsLeaseContext(
                Options, stateDirectory, name, WindowsProtectedPaths.Create(stateDirectory), journal);
            acls = WindowsAclLease.Create(profile, appContainer.Sid, context);
            WindowsScratchFolder.Apply(profile, appContainer, Options.MaxTreeEntries);
            job = WindowsJobObject.Create(profile);
            desktop = Options.UsePrivateDesktop ? WindowsDesktop.Create(appContainer.Sid) : null;
            resources = new WindowsWorkerResources(appContainer, journal, acls, job, desktop);
            capabilities = WindowsCapabilitySet.Create(
                Options.UseLessPrivilegedAppContainer ? WindowsLaunchValidation.LpacCapabilities : []);
            standardInput = new AnonymousPipeServerStream(PipeDirection.Out, HandleInheritability.None);
            standardOutput = new AnonymousPipeServerStream(PipeDirection.In, HandleInheritability.None);
            standardError = new AnonymousPipeServerStream(PipeDirection.In, HandleInheritability.None);
            using var environment = WindowsEnvironment.Create(request, request.Authenticator, appContainer);
            cancellationToken.ThrowIfCancellationRequested();
            var information = WindowsProcessLauncher.Start(
                executable,
                WindowsCommandLine.Create(request),
                profile.WorkingDirectory ?? appContainer.FolderPath,
                new WindowsLaunchSecurity(Options, appContainer, capabilities, job, desktop),
                environment,
                standardInput,
                standardOutput,
                standardError);
            resources.AttachProcess(WindowsNative.SafeWin32Handle.Own(information.process));
            using var thread = WindowsNative.SafeWin32Handle.Own(information.thread);
            standardInput.DisposeLocalCopyOfClientHandle();
            standardOutput.DisposeLocalCopyOfClientHandle();
            standardError.DisposeLocalCopyOfClientHandle();
            // The process starts suspended, so it cannot exit before it is tracked.
            var process = Process.GetProcessById(information.processId);
            if (WindowsNative.ResumeThread(thread.DangerousGetHandle()) == uint.MaxValue)
            {
                process.Dispose();
                throw new System.ComponentModel.Win32Exception(
                    System.Runtime.InteropServices.Marshal.GetLastWin32Error(), "Unable to start the AppContainer worker.");
            }

            var worker = new WorkerProcess(
                process,
                profile.EffectiveMaxLifetime,
                job.Sample,
                standardInput,
                standardOutput,
                standardError,
                resources,
                resources.GetExitCode,
                resources.Terminate,
                resources.ReleaseIsolation);
            transferred = true;
            return worker;
        }
        finally
        {
            capabilities?.Dispose();
            if (!transferred)
            {
                standardInput?.Dispose();
                standardOutput?.Dispose();
                standardError?.Dispose();
                if (resources is not null)
                {
                    resources.Abandon();
                }
                else
                {
                    DisposeUnowned(appContainer, journal, acls, job, desktop);
                }
            }
        }
    }

    private static void DisposeUnowned(
        WindowsAppContainerProfile appContainer,
        WindowsLeaseJournal journal,
        WindowsAclLease? acls,
        WindowsJobObject? job,
        WindowsDesktop? desktop)
    {
        job?.Dispose();
        desktop?.Dispose();
        var errors = acls?.Release() ?? [];
        if (appContainer.Release() is { } error)
        {
            errors.Add(error);
        }

        if (errors.Count == 0)
            journal.Complete();
        else
            journal.Dispose();
        WindowsLeaseOwner.ReleaseProfileName(appContainer.Name);
    }
}
