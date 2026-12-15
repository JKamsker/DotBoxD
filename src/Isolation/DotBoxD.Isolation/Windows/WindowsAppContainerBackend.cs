using System.ComponentModel;
using System.Diagnostics;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace DotBoxD.Isolation;

/// <summary>Windows AppContainer backend with ACL, handle and Job Object enforcement.</summary>
[SupportedOSPlatform("windows10.0.16299")]
public sealed class WindowsAppContainerBackend : IWorkerIsolationBackend
{
    public bool IsSupported(IsolationProfile profile)
        => OperatingSystem.IsWindowsVersionAtLeast(10, 0, 16299) &&
           profile is not null;

    public ValueTask<WorkerProcess> LaunchAsync(
        WorkerLaunchRequest request,
        IsolationProfile profile,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(profile);
        cancellationToken.ThrowIfCancellationRequested();
        if (!IsSupported(profile))
        {
            throw new WorkerIsolationUnavailableException("Windows AppContainer isolation is unavailable.");
        }

        ValidateRequest(request, profile);
        return new ValueTask<WorkerProcess>(LaunchCore(request, profile, cancellationToken));
    }

    private static WorkerProcess LaunchCore(
        WorkerLaunchRequest request,
        IsolationProfile profile,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var appContainer = WindowsAppContainerProfile.Create(request.Identity);
        WindowsAclLease? acls = null;
        WindowsJobObject? job = null;
        AnonymousPipeServerStream? standardInput = null;
        AnonymousPipeServerStream? standardOutput = null;
        AnonymousPipeServerStream? standardError = null;
        var resourcesTransferred = false;
        try
        {
            acls = WindowsAclLease.Create(profile, appContainer.Sid);
            job = WindowsJobObject.Create(profile);
            standardInput = new AnonymousPipeServerStream(PipeDirection.Out, HandleInheritability.Inheritable);
            standardOutput = new AnonymousPipeServerStream(PipeDirection.In, HandleInheritability.Inheritable);
            standardError = new AnonymousPipeServerStream(PipeDirection.In, HandleInheritability.Inheritable);
            return LaunchProcess(
                request,
                profile,
                appContainer,
                acls,
                job,
                standardInput,
                standardOutput,
                standardError,
                ref resourcesTransferred,
                cancellationToken);
        }
        finally
        {
            if (!resourcesTransferred)
            {
                standardInput?.Dispose();
                standardOutput?.Dispose();
                standardError?.Dispose();
                job?.Dispose();
                acls?.Dispose();
                appContainer.Dispose();
            }
        }
    }

    private static WorkerProcess LaunchProcess(
        WorkerLaunchRequest request,
        IsolationProfile profile,
        WindowsAppContainerProfile appContainer,
        WindowsAclLease acls,
        WindowsJobObject job,
        AnonymousPipeServerStream standardInput,
        AnonymousPipeServerStream standardOutput,
        AnonymousPipeServerStream standardError,
        ref bool resourcesTransferred,
        CancellationToken cancellationToken)
    {
        using var attributes = new WindowsAttributeList();
        var childHandles = new[]
        {
            standardInput.ClientSafePipeHandle.DangerousGetHandle(),
            standardOutput.ClientSafePipeHandle.DangerousGetHandle(),
            standardError.ClientSafePipeHandle.DangerousGetHandle()
        };
        attributes.AddSecurityCapabilities(appContainer.SidPointer);
        attributes.AddHandleList(childHandles);
        // Establish containment as part of CreateProcess, before any worker code can run.
        attributes.AddJob(job);
        // AppContainer startup on legacy Win32 images can fail during DLL initialization when
        // the child-process-policy attribute is combined with redirected handles. The Job Object
        // still bounds process-tree membership and active process count.

        var startupInfo = new WindowsNative.StartupInfoEx
        {
            startupInfo = new WindowsNative.StartupInfo
            {
                cb = System.Runtime.InteropServices.Marshal.SizeOf<WindowsNative.StartupInfoEx>(),
                flags = 0x00000100,
                standardInput = childHandles[0],
                standardOutput = childHandles[1],
                standardError = childHandles[2]
            },
            attributeList = attributes.Pointer
        };
        using var environment = WindowsEnvironment.Create(request, request.Authenticator, appContainer);
        WindowsNative.ProcessInformation processInformation = default;
        var processCreated = false;
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!WindowsNative.CreateProcessW(
                    Path.GetFullPath(request.ExecutablePath),
                    WindowsCommandLine.Create(request),
                    IntPtr.Zero,
                    IntPtr.Zero,
                    inheritHandles: true,
                    WindowsNative.ExtendedStartupInfoPresent |
                        WindowsNative.CreateUnicodeEnvironment |
                        WindowsNative.CreateNoWindow,
                    environment.Pointer,
                    profile.WorkingDirectory ?? appContainer.FolderPath,
                    ref startupInfo,
                    out processInformation))
            {
                var error = Marshal.GetLastWin32Error();
                throw new Win32Exception(error, $"Unable to create the AppContainer worker (Win32 error {error}).");
            }

            processCreated = true;
            standardInput.DisposeLocalCopyOfClientHandle();
            standardOutput.DisposeLocalCopyOfClientHandle();
            standardError.DisposeLocalCopyOfClientHandle();
            var process = Process.GetProcessById(processInformation.processId);
            WindowsNative.CloseHandle(processInformation.thread);
            processInformation.thread = IntPtr.Zero;
            var processHandle = WindowsNative.SafeWin32Handle.Own(processInformation.process);
            processInformation.process = IntPtr.Zero;
            var resources = new WindowsWorkerResources(appContainer, acls, job, processHandle);
            try
            {
                var worker = new WorkerProcess(
                    process,
                    profile.EffectiveMaxLifetime,
                    job.Sample,
                    standardInput,
                    standardOutput,
                    standardError,
                    resources,
                    resources.GetExitCode,
                    job.Dispose,
                    resources.ReleaseIsolation);
                resourcesTransferred = true;
                return worker;
            }
            catch
            {
                process.Dispose();
                resources.Dispose();
                throw;
            }
        }
        catch
        {
            if (processCreated && processInformation.process != IntPtr.Zero)
            {
                WindowsNative.TerminateProcess(processInformation.process, 1);
            }

            throw;
        }
        finally
        {
            if (processInformation.thread != IntPtr.Zero)
            {
                WindowsNative.CloseHandle(processInformation.thread);
            }

            if (processInformation.process != IntPtr.Zero)
            {
                WindowsNative.CloseHandle(processInformation.process);
            }
        }
    }

    private static void ValidateRequest(WorkerLaunchRequest request, IsolationProfile profile)
    {
        var executable = Path.GetFullPath(request.ExecutablePath);
        if (!Path.IsPathFullyQualified(request.ExecutablePath) ||
            !profile.ReadPaths.Any(path => IsWithin(path, executable)))
        {
            throw new WorkerLaunchException("Worker executable must be a non-reparse file in an explicitly readable path.");
        }

        WindowsAclLease.ValidatePath(executable);
        if (!File.Exists(executable))
            throw new WorkerLaunchException("The worker executable must be a file.");
        if (profile.WorkingDirectory is { } workingDirectory)
        {
            WindowsAclLease.ValidatePath(workingDirectory);
            if (!Directory.Exists(workingDirectory) ||
                !profile.ReadPaths.Concat(profile.WritePaths).Any(path => IsWithin(path, workingDirectory)))
                throw new WorkerLaunchException("Worker working directory must be inside an explicitly granted path.");
        }

        ValidateEnvironment(request.EnvironmentVariables);
        ValidateLimits(profile);
    }

    private static void ValidateEnvironment(IReadOnlyDictionary<string, string> environment)
    {
        foreach (var (name, value) in environment)
        {
            if (string.IsNullOrWhiteSpace(name) || name.Contains('=') || name.Contains('\0') || value.Contains('\0') ||
                string.Equals(name, "DOTBOXD_WORKER_AUTH", StringComparison.OrdinalIgnoreCase))
            {
                throw new WorkerLaunchException("Worker environment contains a reserved or invalid variable.");
            }
        }
    }

    private static void ValidateLimits(IsolationProfile profile)
    {
        if (profile.MaxMemoryBytes < 1 || profile.MaxProcesses < 1 ||
            profile.EffectiveMaxLifetime <= TimeSpan.Zero || profile.EffectiveMaxLifetime.TotalMilliseconds > int.MaxValue ||
            profile.EffectiveMaxCpuTime <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(profile), "Worker limits must be positive.");
        }
    }

    private static bool IsWithin(string root, string path)
    {
        var normalizedRoot = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        var normalizedPath = Path.GetFullPath(path);
        return normalizedPath.StartsWith(normalizedRoot, StringComparison.OrdinalIgnoreCase) ||
            string.Equals(normalizedPath, normalizedRoot.TrimEnd(Path.DirectorySeparatorChar), StringComparison.OrdinalIgnoreCase);
    }

    private sealed class WindowsWorkerResources(
        WindowsAppContainerProfile appContainer,
        WindowsAclLease acls,
        WindowsJobObject job,
        WindowsNative.SafeWin32Handle processHandle) : IDisposable
    {
        private readonly Lock _gate = new();

        public int GetExitCode()
        {
            if (!WindowsNative.GetExitCodeProcess(processHandle, out var exitCode))
            {
                throw new Win32Exception(Marshal.GetLastWin32Error(), "Unable to read the worker exit code.");
            }

            return unchecked((int)exitCode);
        }

        public void ReleaseIsolation()
        {
            lock (_gate)
            {
                job.Dispose();
                acls.Dispose();
                appContainer.Dispose();
            }
        }

        public void Dispose()
        {
            ReleaseIsolation();
            processHandle.Dispose();
        }
    }

}
