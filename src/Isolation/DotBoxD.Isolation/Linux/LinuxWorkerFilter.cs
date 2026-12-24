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
    private const uint FamilyNotSupported = 0x00050061;
    private const uint NotEqual = 1;
    private const uint Equal = 4;
    private const uint GreaterOrEqual = 5;
    private const uint MaskedEqual = 7;
    private const ulong CloneThread = 0x10000;
    private const ulong UnixFamily = 1;

    // Namespace, mount, kernel-state, tracing and cross-process inspection calls a worker never needs.
    private static readonly string[] Denied =
    [
        "unshare", "setns", "mount", "umount2", "pivot_root", "chroot", "fsopen", "fsconfig", "fsmount",
        "fspick", "open_tree", "move_mount", "mount_setattr", "ptrace", "process_vm_readv",
        "process_vm_writev", "kcmp", "pidfd_getfd", "bpf", "perf_event_open", "userfaultfd", "keyctl",
        "add_key", "request_key", "io_uring_setup", "io_uring_enter", "io_uring_register",
        "open_by_handle_at", "name_to_handle_at", "syslog", "personality", "kexec_load",
        "kexec_file_load", "init_module", "finit_module", "delete_module", "acct", "quotactl",
        "quotactl_fd", "swapon", "swapoff", "reboot", "lookup_dcookie",
        // Kernel objects counted against the host account's per-user quotas, not the worker's cgroup: a worker
        // holding a few hundred of them would leave the host user none (file watchers, message queues).
        "inotify_init1", "fanotify_init", "mq_open",
    ];

    // Calls that exist only on x64.
    private static readonly string[] DeniedX64 = ["fork", "vfork", "modify_ldt", "iopl", "ioperm", "uselib", "inotify_init"];

    // Newer calls share one number on x64 and arm64. Older libseccomp builds may not know their names.
    private static readonly Dictionary<string, int> UnifiedNumbers = new(StringComparer.Ordinal)
    {
        ["io_uring_setup"] = 425,
        ["io_uring_enter"] = 426,
        ["io_uring_register"] = 427,
        ["open_tree"] = 428,
        ["move_mount"] = 429,
        ["fsopen"] = 430,
        ["fsconfig"] = 431,
        ["fsmount"] = 432,
        ["fspick"] = 433,
        ["clone3"] = 435,
        ["pidfd_getfd"] = 438,
        ["mount_setattr"] = 442,
        ["quotactl_fd"] = 443,
    };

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

    /// <summary>Returns a pipe whose inheritable client end carries the compiled filter.</summary>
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
            var denied = RuntimeInformation.ProcessArchitecture == Architecture.X64 ? Denied.Concat(DeniedX64) : Denied;
            foreach (var syscall in denied)
            {
                Add(filter, syscall, PermissionDenied);
            }

            AddSocketFamilies(filter);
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

    // Permit only AF_UNIX, AF_INET and AF_INET6 sockets. The network namespace scopes the IP families.
    // AF_VSOCK, AF_NETLINK, AF_PACKET, AF_ALG and other families are not namespaced or not needed.
    // libseccomp ANDs comparisons inside one rule and rejects two on the same argument, so the
    // denied ranges are expressed as separate rules.
    private static void AddSocketFamilies(IntPtr filter)
    {
        Add(filter, "socket", FamilyNotSupported, new Comparison(0, Equal, 0, 0));
        for (ulong family = 3; family < 10; family++)
        {
            Add(filter, "socket", FamilyNotSupported, new Comparison(0, Equal, family, 0));
        }

        Add(filter, "socket", FamilyNotSupported, new Comparison(0, GreaterOrEqual, 11, 0));
        Add(filter, "socketpair", FamilyNotSupported, new Comparison(0, NotEqual, UnixFamily, 0));
    }

    private static void Add(IntPtr filter, string name, uint action, params Comparison[] comparisons)
    {
        var number = seccomp_syscall_resolve_name(name);
        if (number < 0 && !UnifiedNumbers.TryGetValue(name, out number))
        {
            throw new WorkerLaunchException("Cannot configure the worker syscall filter.");
        }

        if (seccomp_rule_add_array(filter, action, number, (uint)comparisons.Length, comparisons) != 0)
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
