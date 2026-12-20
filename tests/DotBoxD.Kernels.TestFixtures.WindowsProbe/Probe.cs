using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Principal;
using Microsoft.Win32;

namespace DotBoxD.Kernels.TestFixtures.WindowsProbe;

[SupportedOSPlatform("windows10.0.16299")]
internal static class Probe
{
    public static async Task<int> RunAsync(string[] args)
    {
        try
        {
            switch (args)
            {
                case ["echo"]:
                    Console.Out.WriteLine("probe-ok");
                    return 0;
                case ["stdio"]:
                    Console.Out.WriteLine("echo:" + Console.In.ReadLine());
                    return 0;
                case ["read", var path]:
                    Console.Out.Write(File.ReadAllText(path));
                    return 0;
                case ["write", var path]:
                    File.WriteAllText(path, "probe");
                    return 0;
                case ["registry", var key]:
                    using (var opened = Registry.LocalMachine.OpenSubKey(key))
                    {
                        return opened is null ? 1 : 0;
                    }

                case ["connect", var host, var port]:
                    return await ConnectAsync(IPAddress.Parse(host), int.Parse(port, System.Globalization.CultureInfo.InvariantCulture));
                case ["dns", var name]:
                    return (await Dns.GetHostAddressesAsync(name)).Length > 0 ? 0 : 1;
                case ["clipboard"]:
                    return ReadClipboard();
                case ["desktop"]:
                    Console.Out.WriteLine(DesktopName());
                    return 0;
                case ["spin-kernel"]:
                    SpinKernel();
                    return 0;
                case ["allocate", var megabytes]:
                    return Allocate(int.Parse(megabytes, System.Globalization.CultureInfo.InvariantCulture));
                case ["spawn", var executable]:
                    using (var child = Process.Start(new ProcessStartInfo(executable, "/d /c exit 0") { UseShellExecute = false }))
                    {
                        child?.WaitForExit();
                        return child is null ? 1 : 0;
                    }

                case ["spawn-descendant", var executable]:
                    // Leaves a long-running child behind and exits; the host must kill it.
                    var descendant = Process.Start(new ProcessStartInfo(executable, "/d /c for /L %i in (1,0,2) do @rem") { UseShellExecute = false });
                    Console.Out.WriteLine(descendant?.Id.ToString(System.Globalization.CultureInfo.InvariantCulture));
                    return descendant is null ? 1 : 0;
                case ["crash-host", var stateDirectory, var writable]:
                    return await CrashHost.RunAsync(stateDirectory, writable);
                case ["fill", var where, var megabytes]:
                    return Scratch.Fill(where, int.Parse(megabytes, System.Globalization.CultureInfo.InvariantCulture));
                case ["share", var path, var sid]:
                    return Share(path, new SecurityIdentifier(sid));
                default:
                    return 2;
            }
        }
        catch (Exception exception) when (exception is UnauthorizedAccessException or IOException or
            SocketException or System.ComponentModel.Win32Exception or System.Security.SecurityException or
            OutOfMemoryException or InvalidOperationException or TypeInitializationException)
        {
            Console.Out.WriteLine("denied: " + exception.GetType().Name +
                (exception is System.ComponentModel.Win32Exception win32 ? " " + win32.NativeErrorCode.ToString(System.Globalization.CultureInfo.InvariantCulture) : string.Empty));
            return 1;
        }
    }

    private static async Task<int> ConnectAsync(IPAddress address, int port)
    {
        using var socket = new Socket(address.AddressFamily, SocketType.Stream, ProtocolType.Tcp);
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(2));
        try
        {
            await socket.ConnectAsync(new IPEndPoint(address, port), timeout.Token);
            return 0;
        }
        catch (OperationCanceledException)
        {
            return 1;
        }
    }

    private static int ReadClipboard()
    {
        if (!OpenClipboard(IntPtr.Zero))
        {
            Console.Out.WriteLine("denied: " + Marshal.GetLastWin32Error());
            return 1;
        }

        try
        {
            const uint unicodeText = 13;
            return GetClipboardData(unicodeText) == IntPtr.Zero && Marshal.GetLastWin32Error() != 0 ? 1 : 0;
        }
        finally
        {
            CloseClipboard();
        }
    }

    private static string DesktopName()
    {
        var desktop = GetThreadDesktop(GetCurrentThreadId());
        var buffer = new char[256];
        return GetUserObjectInformationW(desktop, 2, buffer, (uint)(buffer.Length * sizeof(char)), out _)
            ? new string(buffer).TrimEnd('\0')
            : "unknown:" + Marshal.GetLastWin32Error();
    }

    private static void SpinKernel()
    {
        // Each call enters the kernel and does almost nothing in user mode.
        var path = Environment.SystemDirectory;
        while (true)
        {
            _ = GetFileAttributesW(path);
        }
    }

    private static int Allocate(int megabytes)
    {
        var blocks = new List<byte[]>();
        for (var index = 0; index < megabytes; index++)
        {
            var block = GC.AllocateUninitializedArray<byte>(1024 * 1024);
            for (var offset = 0; offset < block.Length; offset += 4096)
            {
                block[offset] = 1;
            }

            blocks.Add(block);
        }

        return blocks.Count == megabytes ? 0 : 1;
    }

    private static int Share(string path, SecurityIdentifier sid)
    {
        // Creates a file with an explicit, inheritance-protected DACL naming another SID.
        var security = new FileSecurity();
        security.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
        security.AddAccessRule(new FileSystemAccessRule(sid, FileSystemRights.FullControl, AccessControlType.Allow));
        security.AddAccessRule(new FileSystemAccessRule(
            WindowsIdentity.GetCurrent().User!, FileSystemRights.FullControl, AccessControlType.Allow));
        using var stream = new FileInfo(path).Create(FileMode.CreateNew, FileSystemRights.FullControl, FileShare.None, 4096, FileOptions.None, security);
        stream.WriteByte(1);
        return 0;
    }

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool OpenClipboard(IntPtr owner);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr GetClipboardData(uint format);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CloseClipboard();

    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr GetThreadDesktop(uint threadId);

    [DllImport("kernel32.dll")]
    private static extern uint GetCurrentThreadId();

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetUserObjectInformationW(IntPtr handle, int index, [Out] char[] information, uint length, out uint needed);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern uint GetFileAttributesW(string path);
}
