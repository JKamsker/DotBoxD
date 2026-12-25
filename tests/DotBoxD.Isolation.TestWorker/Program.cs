using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using DotBoxD.Isolation;
using DotBoxD.Isolation.TestWorker;

// Each mode prints "name=result" lines and never cooperates with its limits.
return args switch
{
    ["syscalls"] => ProbeSyscalls(),
    ["network", var abstractName] => await ProbeNetworkAsync(abstractName),
    ["memfd"] => FillMemfd(),
    ["handshake"] => await CompleteHandshakeAsync(),
    _ => 64,
};

static async Task<int> CompleteHandshakeAsync()
{
    var authenticator = WorkerIpcAuthenticator.FromToken(
        Environment.GetEnvironmentVariable("DOTBOXD_WORKER_AUTH")!);
    var challenge = await WorkerIpcProtocol.ReadChallengeAsync(Console.OpenStandardInput());
    await WorkerIpcProtocol.WriteProofAsync(Console.OpenStandardOutput(), authenticator.CreateProof(challenge));
    await Task.Delay(Timeout.InfiniteTimeSpan);
    return 0;
}

static int ProbeSyscalls()
{
    const int cloneNewUser = 0x10000000;
    Report("unshare", Native.unshare(cloneNewUser));
    Report("ptrace", (int)Native.ptrace(0, 0, IntPtr.Zero, IntPtr.Zero));
    Report("mount", Native.mount("none", "/tmp", "tmpfs", 0, IntPtr.Zero));
    Report("personality", Native.personality(0x0040000));
    Report("inotify", Native.inotify_init1(0));
    Report("socket-vsock", Native.socket(40, 1, 0));
    Report("socket-netlink", Native.socket(16, 3, 0));
    Report("socket-packet", Native.socket(17, 3, 0));
    Report("socket-unix", Native.socket(1, 1, 0));
    Report("socket-inet", Native.socket(2, 1, 0));
    return 0;
}

static void Report(string name, int result)
    => Console.WriteLine(result < 0 ? $"{name}=errno{Marshal.GetLastPInvokeError()}" : $"{name}=allowed");

static async Task<int> ProbeNetworkAsync(string abstractName)
{
    Console.WriteLine("external=" + await ConnectAsync(new IPEndPoint(IPAddress.Parse("1.1.1.1"), 443)));
    Console.WriteLine("abstract=" + await ConnectAsync(new UnixDomainSocketEndPoint("\0" + abstractName)));
    return 0;
}

static async Task<string> ConnectAsync(EndPoint endpoint)
{
    using var socket = new Socket(endpoint.AddressFamily, SocketType.Stream, ProtocolType.Unspecified);
    using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(2));
    try
    {
        await socket.ConnectAsync(endpoint, timeout.Token);
        return "connected";
    }
    catch (SocketException ex)
    {
        return ex.SocketErrorCode.ToString();
    }
    catch (OperationCanceledException)
    {
        return "timeout";
    }
}

static int FillMemfd()
{
    var fd = Native.memfd_create("fill", 0);
    if (fd < 0)
        return 65;
    using var stream = new FileStream(new Microsoft.Win32.SafeHandles.SafeFileHandle(fd, true), FileAccess.Write);
    var chunk = new byte[1024 * 1024];
    Array.Fill(chunk, (byte)1);
    for (var mebibytes = 1; ; mebibytes++)
    {
        stream.Write(chunk);
        Console.WriteLine($"written={mebibytes}");
    }
}

namespace DotBoxD.Isolation.TestWorker
{
    internal static class Native
    {
        [DllImport("libc", SetLastError = true)]
        internal static extern int unshare(int flags);

        [DllImport("libc", SetLastError = true)]
        internal static extern long ptrace(long request, int pid, IntPtr address, IntPtr data);

        [DllImport("libc", SetLastError = true)]
        internal static extern int mount(string source, string target, string type, ulong flags, IntPtr data);

        [DllImport("libc", SetLastError = true)]
        internal static extern int personality(uint persona);

        [DllImport("libc", SetLastError = true)]
        internal static extern int inotify_init1(int flags);

        [DllImport("libc", SetLastError = true)]
        internal static extern int socket(int domain, int type, int protocol);

        [DllImport("libc", SetLastError = true)]
        internal static extern int memfd_create(string name, uint flags);
    }
}
