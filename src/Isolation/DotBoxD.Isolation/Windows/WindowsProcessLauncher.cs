using System.ComponentModel;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace DotBoxD.Isolation;

/// <summary>Creates the suspended AppContainer process with its token, job, desktop and handle policy.</summary>
[SupportedOSPlatform("windows")]
internal static class WindowsProcessLauncher
{
    /// <summary>
    /// Pipe ends are created non-inheritable and only marked inheritable inside this lock, right
    /// around CreateProcess. Another component that calls CreateProcess with bInheritHandles=TRUE
    /// without an explicit handle list during that window could still inherit them; .NET's own
    /// Process.Start uses a separate lock, so that residual race remains for concurrent starts.
    /// </summary>
    private static readonly Lock InheritanceGate = new();

    public static WindowsNative.ProcessInformation Start(
        string executable,
        System.Text.StringBuilder commandLine,
        string workingDirectory,
        WindowsLaunchSecurity security,
        WindowsEnvironment environment,
        AnonymousPipeServerStream standardInput,
        AnonymousPipeServerStream standardOutput,
        AnonymousPipeServerStream standardError)
    {
        using var attributes = new WindowsAttributeList();
        var childHandles = new[]
        {
            standardInput.ClientSafePipeHandle.DangerousGetHandle(),
            standardOutput.ClientSafePipeHandle.DangerousGetHandle(),
            standardError.ClientSafePipeHandle.DangerousGetHandle()
        };
        attributes.AddSecurityCapabilities(security.AppContainer.SidPointer, security.Capabilities);
        if (security.Options.UseLessPrivilegedAppContainer)
        {
            attributes.AddAllApplicationPackagesOptOut();
        }

        if (security.Options.RestrictChildProcesses)
        {
            attributes.AddChildProcessRestricted();
        }

        // Only these three handles are inherited even though bInheritHandles must be TRUE.
        attributes.AddHandleList(childHandles);
        // Establish containment as part of CreateProcess, before any worker code can run.
        attributes.AddJob(security.Job);

        var startupInfo = new WindowsNative.StartupInfoEx
        {
            startupInfo = new WindowsNative.StartupInfo
            {
                cb = Marshal.SizeOf<WindowsNative.StartupInfoEx>(),
                desktop = security.Desktop?.NamePointer ?? IntPtr.Zero,
                flags = WindowsNative.StartfUseStdHandles,
                standardInput = childHandles[0],
                standardOutput = childHandles[1],
                standardError = childHandles[2]
            },
            attributeList = attributes.Pointer
        };
        var pipes = new SafeHandle[] { standardInput.ClientSafePipeHandle, standardOutput.ClientSafePipeHandle, standardError.ClientSafePipeHandle };
        lock (InheritanceGate)
        {
            SetInheritable(pipes, inheritable: true);
            try
            {
                if (!WindowsNative.CreateProcessW(
                        executable,
                        commandLine,
                        IntPtr.Zero,
                        IntPtr.Zero,
                        inheritHandles: true,
                        // DETACHED_PROCESS: no console, so Windows never starts a conhost.exe
                        // child for the worker. A console would fail DLL initialization under
                        // the child-process policy; the worker only uses its redirected handles.
                        WindowsNative.ExtendedStartupInfoPresent |
                            WindowsNative.CreateUnicodeEnvironment |
                            WindowsNative.DetachedProcess |
                            WindowsNative.CreateSuspended,
                        environment.Pointer,
                        workingDirectory,
                        ref startupInfo,
                        out var processInformation))
                {
                    var error = Marshal.GetLastWin32Error();
                    throw new Win32Exception(error, $"Unable to create the AppContainer worker (Win32 error {error}).");
                }

                return processInformation;
            }
            finally
            {
                SetInheritable(pipes, inheritable: false);
            }
        }
    }

    private static void SetInheritable(SafeHandle[] handles, bool inheritable)
    {
        foreach (var handle in handles)
        {
            if (!WindowsNative.SetHandleInformation(
                    handle, WindowsNative.HandleFlagInherit, inheritable ? WindowsNative.HandleFlagInherit : 0) &&
                inheritable)
            {
                throw new Win32Exception(Marshal.GetLastWin32Error(), "Unable to prepare the worker standard handles.");
            }
        }
    }
}

/// <summary>Token, containment and desktop settings applied to one worker launch.</summary>
[SupportedOSPlatform("windows")]
internal sealed record WindowsLaunchSecurity(
    WindowsAppContainerOptions Options,
    WindowsAppContainerProfile AppContainer,
    WindowsCapabilitySet Capabilities,
    WindowsJobObject Job,
    WindowsDesktop? Desktop);
