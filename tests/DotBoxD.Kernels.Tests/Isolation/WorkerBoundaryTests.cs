using DotBoxD.Capabilities;
using DotBoxD.Isolation;
using DotBoxD.Services.Protocol;

namespace DotBoxD.Kernels.Tests.Isolation;

public sealed class WorkerBoundaryTests
{
    [Fact]
    public async Task LinuxWorkersCanReadOnlyTheirOwnPrivateMount()
    {
        var backend = new LinuxBubblewrapBackend();
        if (!backend.IsSupported(Profile(TimeSpan.FromSeconds(10))))
            return;

        var root = Directory.CreateTempSubdirectory("dotboxd-workers-");
        try
        {
            var first = root.CreateSubdirectory("first worker");
            var second = root.CreateSubdirectory("second worker");
            await File.WriteAllTextAsync(Path.Combine(first.FullName, "data"), "alpha\n");
            await File.WriteAllTextAsync(Path.Combine(second.FullName, "data"), "beta\n");
            await using var a = await LaunchReaderAsync(backend, first, second);
            await using var b = await LaunchReaderAsync(backend, second, first);
            using var outputA = new StreamReader(a.StandardOutput);
            using var outputB = new StreamReader(b.StandardOutput);
            Assert.Equal("alpha", await outputA.ReadLineAsync());
            Assert.Equal("beta", await outputB.ReadLineAsync());

            // Both workers have proved they can read their own files. Release both to check the sibling.
            await a.StandardInput.WriteAsync("\n"u8.ToArray());
            await b.StandardInput.WriteAsync("\n"u8.ToArray());
            Assert.Equal(0, await a.WaitForExitAsync());
            Assert.Equal(0, await b.WaitForExitAsync());
        }
        finally
        {
            root.Delete(recursive: true);
        }
    }

    private static ValueTask<WorkerProcess> LaunchReaderAsync(
        LinuxBubblewrapBackend backend, DirectoryInfo own, DirectoryInfo other)
    {
        const string script = """
            read -r value < "$1/data" || exit 1
            echo "$value"
            read -r signal || exit 2
            test ! -e "$2/data" || exit 3
            if read -r value < "$2/data"; then exit 4; fi
            exit 0
            """;
        var profile = new IsolationProfile("private-reader", AllowedReadPaths: ["/bin", own.FullName],
            MaxProcesses: 256, MaxLifetime: TimeSpan.FromSeconds(10))
        { RequireAuthenticatedIpc = false };
        var request = new WorkerLaunchRequest(new PluginIdentity(own.Name, "1"), "/bin/sh",
            ["-c", script, "reader", own.FullName, other.FullName]);
        return backend.LaunchAsync(request, profile);
    }

    [Fact]
    public async Task UsageIncludesTheIsolatedPayloadAndEndsOnStop()
    {
        var backend = new LinuxBubblewrapBackend();
        var profile = Profile(TimeSpan.FromSeconds(10));
        if (!backend.IsSupported(profile))
            return;

        var supervisor = new WorkerSupervisor(backend);
        await using var worker = await supervisor.StartAsync(Shell("echo ready; while :; do :; done"), profile);
        using var output = new StreamReader(worker.StandardOutput);
        Assert.Equal("ready", await output.ReadLineAsync());
        Assert.Null(supervisor.GetUsage("unrelated"));
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        while (supervisor.GetUsage("boundary") is not { CpuTime.TotalMilliseconds: > 0, ResidentBytes: > 0, ProcessCount: > 1 })
            await Task.Delay(20, deadline.Token);

        await supervisor.StopAsync("boundary");
        Assert.Null(supervisor.GetUsage("boundary"));
        Assert.Null(worker.GetUsage());
    }

    [Fact]
    public async Task LifetimeStartsAtLaunchEvenWithoutAWaiter()
    {
        var backend = new LinuxBubblewrapBackend();
        var profile = Profile(TimeSpan.FromMilliseconds(500));
        if (!backend.IsSupported(profile))
            return;
        await using var worker = await backend.LaunchAsync(Shell("echo ready; while :; do :; done"), profile);
        using var output = new StreamReader(worker.StandardOutput);
        Assert.Equal("ready", await output.ReadLineAsync());
        await Task.Delay(TimeSpan.FromSeconds(1));
        Assert.True(worker.HasExited);
    }

    [Fact]
    public async Task ChildProcessCreationIsDeniedAndWorkerFailureDoesNotPreventRestart()
    {
        var backend = new LinuxBubblewrapBackend();
        var profile = Profile(TimeSpan.FromSeconds(5));
        if (!backend.IsSupported(profile))
            return;
        var supervisor = new WorkerSupervisor(backend);
        var request = Shell("echo ready; /bin/true && echo created; exit 42");
        await using var worker = await supervisor.StartAsync(request, profile);
        using var output = new StreamReader(worker.StandardOutput);
        Assert.Equal("ready", await output.ReadLineAsync());
        Assert.NotEqual(0, await worker.WaitForExitAsync());
        Assert.Null(await output.ReadLineAsync());
        Assert.Null(supervisor.GetUsage("boundary"));

        await using var restarted = await supervisor.StartAsync(Shell("exit 0"), profile);
        Assert.Equal(0, await restarted.WaitForExitAsync());
        await supervisor.StopAllAsync();
    }

    [Fact]
    public async Task WorkerFramesAreBoundedBeforeDispatch()
    {
        using var control = MessageFramer.FrameToPayload(4, MessageType.Cancel, []);
        using var input = new MemoryStream();
        await input.WriteAsync(control.Memory);
        await input.WriteAsync(control.Memory);
        input.Position = 0;
        await using var channel = new WorkerRpcChannel(input, Stream.Null, maxFramesPerSecond: 1);
        using var first = await channel.ReceiveAsync();
        Assert.Equal(control.Length, first.Length);
        await Assert.ThrowsAsync<InvalidDataException>(() => channel.ReceiveAsync());
        Assert.False(channel.IsConnected);

        await using var oversized = new WorkerRpcChannel(new MemoryStream([255, 255, 255, 127]), Stream.Null, 256);
        await Assert.ThrowsAsync<InvalidDataException>(() => oversized.ReceiveAsync());
    }

    [Fact]
    public async Task MalformedEnvelopeClosesChannel()
    {
        using var malformed = MessageFramer.FrameToPayload(3, MessageType.Request, [255, 255, 255, 127]);
        await using var channel = new WorkerRpcChannel(new MemoryStream(malformed.Memory.ToArray()), Stream.Null);
        await Assert.ThrowsAsync<InvalidDataException>(() => channel.ReceiveAsync());
        Assert.False(channel.IsConnected);
    }

    private static WorkerLaunchRequest Shell(string script) =>
        new(new PluginIdentity("boundary", "1"), "/bin/sh", ["-c", script]);

    private static IsolationProfile Profile(TimeSpan lifetime) =>
        new("boundary", AllowedReadPaths: ["/bin"], MaxLifetime: lifetime, MaxProcesses: 256)
        {
            RequireAuthenticatedIpc = false
        };
}
