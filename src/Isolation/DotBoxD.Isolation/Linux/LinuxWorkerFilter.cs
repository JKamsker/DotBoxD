using System.IO.Pipes;
using System.Runtime.InteropServices;

namespace DotBoxD.Isolation;

/// <summary>Produces a native-architecture filter for bubblewrap before launching untrusted code.</summary>
internal static class LinuxWorkerFilter
{
    private const string Library = "libseccomp.so.2";
    private const uint Allow = 0x7fff0000;
    private const uint PermissionDenied = 0x00050001;
    private const uint NotImplemented = 0x00050026;
    private const uint MaskedEqual = 7;
    private const ulong CloneThread = 0x10000;

    public static bool IsSupported()
    {
        if (!OperatingSystem.IsLinux() || RuntimeInformation.ProcessArchitecture is not (Architecture.X64 or Architecture.Arm64) ||
            !NativeLibrary.TryLoad(Library, out var handle))
        {
            return false;
        }
        NativeLibrary.Free(handle);
        return true;
    }

    public static AnonymousPipeServerStream Create()
    {
        var filter = seccomp_init(Allow);
        if (filter == IntPtr.Zero)
        {
            throw new WorkerLaunchException("Cannot initialize the worker syscall filter.");
        }

        try
        {
            // clone3 hides flags behind a pointer. Force libc to fall back to inspectable clone flags.
            Add(filter, "clone3", NotImplemented);
            Add(filter, "clone", PermissionDenied, new Comparison(0, MaskedEqual, CloneThread, 0));
            if (RuntimeInformation.ProcessArchitecture == Architecture.X64)
            {
                Add(filter, "fork", PermissionDenied);
                Add(filter, "vfork", PermissionDenied);
            }

            foreach (var syscall in new[] { "unshare", "setns", "mount", "ptrace", "bpf", "keyctl", "add_key",
                         "request_key", "perf_event_open", "userfaultfd", "io_uring_setup", "open_by_handle_at" })
            {
                Add(filter, syscall, PermissionDenied);
            }

            var pipe = new AnonymousPipeServerStream(PipeDirection.Out, HandleInheritability.Inheritable);
            if (seccomp_export_bpf(filter, pipe.SafePipeHandle.DangerousGetHandle().ToInt32()) != 0)
            {
                pipe.Dispose();
                throw new WorkerLaunchException("Cannot export the worker syscall filter.");
            }
            return pipe;
        }
        finally
        {
            seccomp_release(filter);
        }
    }

    private static void Add(IntPtr filter, string name, uint action, params Comparison[] comparisons)
    {
        var number = seccomp_syscall_resolve_name(name);
        if (number < 0 || seccomp_rule_add_array(filter, action, number, (uint)comparisons.Length, comparisons) != 0)
        {
            throw new WorkerLaunchException("Cannot configure the worker syscall filter.");
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private readonly record struct Comparison(uint Argument, uint Operator, ulong Mask, ulong Value);

    [DllImport(Library)]
    private static extern IntPtr seccomp_init(uint action);
    [DllImport(Library)]
    private static extern void seccomp_release(IntPtr filter);
    [DllImport(Library)]
    private static extern int seccomp_syscall_resolve_name(string name);
    [DllImport(Library)]
    private static extern int seccomp_rule_add_array(IntPtr filter, uint action, int syscall, uint count, Comparison[] comparisons);
    [DllImport(Library)]
    private static extern int seccomp_export_bpf(IntPtr filter, int fd);
}
