using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace DotBoxD.Isolation;

/// <summary>
/// Everything one Windows worker holds. Release ends the job first, so no worker code runs while
/// grants are removed and writable trees are scrubbed, then deletes the profile. If any step
/// fails, the crash journal is kept for <see cref="WindowsAppContainerBackend.RemoveOrphanedResources"/>
/// and the failure is surfaced from <see cref="Dispose"/>.
/// </summary>
[SupportedOSPlatform("windows")]
internal sealed class WindowsWorkerResources : IDisposable
{
    private static readonly TimeSpan TerminationWait = TimeSpan.FromSeconds(5);
    private readonly Lock _gate = new();
    private readonly WindowsAppContainerProfile _appContainer;
    private readonly WindowsLeaseJournal _journal;
    private readonly WindowsAclLease? _acls;
    private readonly WindowsJobObject? _job;
    private readonly WindowsDesktop? _desktop;
    private WindowsNative.SafeWin32Handle? _processHandle;
    private List<string>? _errors;
    private bool _released;
    private bool _reported;

    public WindowsWorkerResources(
        WindowsAppContainerProfile appContainer,
        WindowsLeaseJournal journal,
        WindowsAclLease? acls,
        WindowsJobObject? job,
        WindowsDesktop? desktop)
    {
        _appContainer = appContainer;
        _journal = journal;
        _acls = acls;
        _job = job;
        _desktop = desktop;
    }

    public void AttachProcess(WindowsNative.SafeWin32Handle processHandle) => _processHandle = processHandle;

    public int GetExitCode()
    {
        if (_processHandle is null || !WindowsNative.GetExitCodeProcess(_processHandle, out var exitCode))
        {
            throw new Win32Exception(Marshal.GetLastWin32Error(), "Unable to read the worker exit code.");
        }

        return unchecked((int)exitCode);
    }

    /// <summary>Kills the whole job (including descendants) and undoes every OS change.</summary>
    public void ReleaseIsolation()
    {
        lock (_gate)
        {
            if (_released)
            {
                return;
            }

            _released = true;
            _job?.TerminateAndWait(TerminationWait);
            _job?.Dispose();
            var errors = _acls?.Release() ?? [];
            if (_appContainer.Release() is { } profileError)
            {
                errors.Add(profileError);
            }

            _desktop?.Dispose();
            if (errors.Count == 0)
            {
                _journal.Complete();
            }
            else
            {
                // Keep the journal so orphan cleanup can retry the remaining steps.
                _journal.Dispose();
            }

            _errors = errors;
            WindowsLeaseOwner.ReleaseProfileName(_appContainer.Name);
        }
    }

    /// <summary>Terminates the job; <see cref="ReleaseIsolation"/> runs when the primary exits.</summary>
    public void Terminate() => _job?.Terminate();

    /// <summary>Releases after a failed launch without masking the launch exception.</summary>
    public void Abandon()
    {
        ReleaseIsolation();
        _processHandle?.Dispose();
    }

    public void Dispose()
    {
        ReleaseIsolation();
        _processHandle?.Dispose();
        lock (_gate)
        {
            if (_reported || _errors is not { Count: > 0 } errors)
            {
                return;
            }

            _reported = true;
            throw new AggregateException(
                "Windows worker isolation cleanup was incomplete. The lease journal was kept; run " +
                "WindowsAppContainerBackend.RemoveOrphanedResources to retry.",
                errors.Select(error => new WorkerLaunchException(error)));
        }
    }
}
