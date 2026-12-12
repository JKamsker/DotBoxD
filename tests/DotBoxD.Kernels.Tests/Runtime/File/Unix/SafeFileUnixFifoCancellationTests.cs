using System.Runtime.InteropServices;
using DotBoxD.Kernels.Bindings;
using DotBoxD.Kernels.Model;
using DotBoxD.Kernels.Policies;
using DotBoxD.Kernels.Runtime;
using DotBoxD.Kernels.Runtime.Bindings;
using DotBoxD.Kernels.Sandbox;

namespace DotBoxD.Kernels.Tests.Runtime.File;

public sealed class SafeFileUnixFifoCancellationTests
{
    [Fact]
    public async Task ReadTextAsync_cancellation_does_not_wait_for_a_fifo_writer()
    {
        if (!OperatingSystem.IsLinux() && !OperatingSystem.IsMacOS())
        {
            return;
        }

        using var temp = TempDirectory.Create();
        var fifoPath = Path.Combine(temp.Path, "settings.txt");
        CreateFifo(fifoPath);

        using var cancellation = new CancellationTokenSource();
        var context = CreateReadContext(temp.Path, cancellation.Token);
        var reachedOpen = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var openScope = SafeFileNoFollow.UseBeforeUnixReadOpenForTests(reachedOpen.SetResult);
        var read = Task.Run(async () =>
        {
            return await SafeFileSystem.ReadTextAsync(context, new SandboxPath("settings.txt"), cancellation.Token);
        });

        var completedBeforeWriter = false;
        try
        {
            await reachedOpen.Task.WaitAsync(TimeSpan.FromSeconds(5));
            cancellation.Cancel();

            completedBeforeWriter = await Task.WhenAny(read, Task.Delay(TimeSpan.FromMilliseconds(750))) == read;
        }
        finally
        {
            ReleaseBlockedReader(fifoPath);
            try
            {
                await read.WaitAsync(TimeSpan.FromSeconds(5));
            }
            catch (SandboxRuntimeException)
            {
                // The assertion below verifies the terminal error after cleanup.
            }
        }

        Assert.True(completedBeforeWriter, "ReadTextAsync remained blocked in Unix FIFO open after cancellation.");
        var exception = await Assert.ThrowsAsync<SandboxRuntimeException>(async () => await read);
        Assert.True(
            exception.Error.Code is SandboxErrorCode.Cancelled or SandboxErrorCode.PermissionDenied,
            $"Expected cancellation or FIFO rejection, but received {exception.Error.Code}.");
    }

    private static SandboxContext CreateReadContext(string root, CancellationToken cancellationToken)
    {
        var policy = SandboxPolicyBuilder.Create()
            .GrantFileRead(root, maxBytesPerRun: 1024)
            .WithFuel(5_000)
            .Build();
        return new SandboxContext(
            SandboxRunId.New(),
            policy,
            new ResourceMeter(policy.ResourceLimits),
            new BindingRegistry([]),
            new InMemoryAuditSink(),
            cancellationToken);
    }

    private static void CreateFifo(string path)
    {
        if (mkfifo(path, 384) != 0)
        {
            throw new IOException($"Could not create test FIFO: {Marshal.GetLastWin32Error()}");
        }
    }

    private static void ReleaseBlockedReader(string path)
    {
        var descriptor = open(path, UnixWriteOnly | UnixNonBlocking, mode: 0);
        if (descriptor != -1)
        {
            _ = close(descriptor);
        }
    }

    private const int UnixWriteOnly = 1;
    private const int LinuxOpenNonBlocking = 0x800;
    private const int MacOpenNonBlocking = 4;
    private static int UnixNonBlocking => OperatingSystem.IsMacOS() ? MacOpenNonBlocking : LinuxOpenNonBlocking;

    [DllImport("libc", SetLastError = true, EntryPoint = "mkfifo")]
    private static extern int mkfifo(string pathname, uint mode);

    [DllImport("libc", SetLastError = true, EntryPoint = "open")]
    private static extern int open(string pathname, int flags, uint mode);

    [DllImport("libc", SetLastError = true, EntryPoint = "close")]
    private static extern int close(int descriptor);

    private sealed class TempDirectory : IDisposable
    {
        private TempDirectory(string path) => Path = path;

        public string Path { get; }

        public static TempDirectory Create()
        {
            var path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "dotboxd-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(path);
            return new TempDirectory(path);
        }

        public void Dispose()
        {
            if (Directory.Exists(Path))
            {
                Directory.Delete(Path, recursive: true);
            }
        }
    }
}
