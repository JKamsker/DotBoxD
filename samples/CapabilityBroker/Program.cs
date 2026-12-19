using System.Net;
using System.Net.Sockets;
using DotBoxD.Capabilities;
using DotBoxD.Codecs.MessagePack;
using DotBoxD.Hosting.Http;
using DotBoxD.Isolation;
using DotBoxD.Pushdown.Services.Capabilities;
using DotBoxD.Services.Exceptions;
using DotBoxD.Services.Peer;

const string readKernel = """
    {
      "id": "reader", "version": "1.0.0",
      "capabilityRequests": [{ "id": "broker.read", "reason": "read private state" }],
      "functions": [{
        "id": "main", "visibility": "entrypoint", "parameters": [], "returnType": "String",
        "body": [{ "op": "return", "value": { "call": "broker.read", "args": [{ "string": "state.txt" }] } }]
      }]
    }
    """;

if (args is ["--worker", var sentinel, var port, var endpoint])
{
    return await RunWorkerAsync(sentinel, int.Parse(port, System.Globalization.CultureInfo.InvariantCulture), endpoint);
}

var directory = Directory.CreateTempSubdirectory("dotboxd-");
try
{
    var root = directory.CreateSubdirectory("private").FullName;
    var protectedFile = Path.Combine(directory.FullName, "other-plugin.txt");
    await File.WriteAllTextAsync(protectedFile, "protected host data");
    using var listener = new TcpListener(IPAddress.Loopback, 0);
    listener.Start();
    var hostPort = ((IPEndPoint)listener.LocalEndpoint).Port;
    var socketPath = OperatingSystem.IsLinux() ? Path.Combine(directory.FullName, "management.sock") : string.Empty;
    using var management = OperatingSystem.IsLinux()
        ? new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified)
        : null;
    if (management is not null)
    {
        management.Bind(new UnixDomainSocketEndPoint(socketPath));
        management.Listen(1);
    }
    Environment.SetEnvironmentVariable("DOTBOXD_HOST_SENTINEL", "host-only");

    using var store = new CapabilityPolicyStore();
    var identity = new PluginIdentity("sample.plugin", "1.0.0");
    CapabilityGrant[] grants =
    [
        new("broker.read", "worker", ["read", "readBytes"]),
        new("broker.write", "worker", ["write", "writeBytes"]),
        new("broker.get", "worker", ["get"]),
        new("kernel.execute", "worker", ["execute"]),
        new("dotboxd.runtime.async"),
        new("file.read", root + "/*", ["read"]),
        new("file.write", root + "/*", ["write"]),
        new("net.http.get", "127.0.0.1", ["get"]),
        new("net.http.get.ipLiteral", "127.0.0.1", ["get"]),
        new("net.http.get.privateNetwork", "127.0.0.1", ["get"])
    ];
    var policy = store.Publish(identity, grants.Select(g => new CapabilityRequest(g.Id)), grants);
    using var lease = store.OpenSession(identity);
    var audit = new CapabilityAuditBuffer();
    var context = new CapabilityBrokerContext(lease.Session, policy, new CapabilityResourceLimits(4096, 4096), audit);
    using var http = new SafeInMemoryHttpMessageInvoker("broker response");
    using var broker = new CapabilityBroker(http);
    var service = new WorkerCapabilities(context, broker, root);
    var runtime = FindDotnetHost();
    var runtimeRoot = Path.GetDirectoryName(runtime)!;
    var module = typeof(Program).Assembly.Location;
    IReadOnlyList<string> runtimePaths = [runtime, Path.Combine(runtimeRoot, "host"), Path.Combine(runtimeRoot, "shared", "Microsoft.NETCore.App")];
    if (OperatingSystem.IsWindows())
    {
        // Less Privileged AppContainer workers cannot read runtime installs that only grant
        // ALL APPLICATION PACKAGES, so the worker runs from a host-owned copy of the runtime.
        runtime = CopyWindowsRuntime(directory.CreateSubdirectory("runtime").FullName);
        runtimePaths = [Path.GetDirectoryName(runtime)!];
    }

    var profile = new IsolationProfile("sample",
        AllowedReadPaths: [.. runtimePaths, Path.GetDirectoryName(module)!],
        MaxMemoryBytes: 4L * 1024 * 1024 * 1024, MaxProcesses: 256, MaxLifetime: TimeSpan.FromSeconds(90));
    var request = new WorkerLaunchRequest(identity, runtime,
        [module, "--worker", protectedFile, hostPort.ToString(System.Globalization.CultureInfo.InvariantCulture), socketPath],
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["DOTNET_EnableDiagnostics"] = "0",
            // Keep the worker bounded without starving the .NET runtime before its RPC
            // handshake completes.
            ["DOTNET_GCHeapHardLimit"] = "67108864",
            ["DOTNET_PROCESSOR_COUNT"] = "2",
            ["DOTNET_SYSTEM_GLOBALIZATION_INVARIANT"] = "1"
        })
    {
        Session = lease.Session,
        Authenticator = WorkerIpcAuthenticator.CreateRandom()
    };
    // Linux launches fail closed without a delegated cgroup v2 parent (see the README).
    // The denied path keeps the broker's private state out of every worker mount on any backend.
    var supervisor = new WorkerSupervisor(
        WorkerIsolationBackendFactory.CreateDefault(new LinuxBubblewrapOptions
        {
            CgroupParentPath = Environment.GetEnvironmentVariable("DOTBOXD_WORKER_CGROUP_PARENT"),
        }),
        new WorkerSupervisorOptions { DeniedPaths = socketPath.Length == 0 ? [root, protectedFile] : [root, protectedFile, socketPath] });
    await using var worker = await supervisor.StartAsync(request, profile);
    // Drain untrusted diagnostics without storing them or copying them into host logs.
    var drain = worker.StandardError.CopyToAsync(Stream.Null);
    using (var otherLease = store.OpenSession(identity))
    {
        await RequireChannelDeniedAsync(worker, otherLease.Session);
    }
    var channel = worker.OpenRpcChannel(context.Session);
    await RequireChannelDeniedAsync(worker, context.Session);
    await using var server = RpcPeer.Over(channel, new MessagePackRpcSerializer(), service.CreatePeerOptions())
        .Provide<IWorkerCapabilities>(service).Start();
    // A final brokered write marks successful completion of the worker's checks.
    // A cold first launch can be slow while antivirus scans the freshly copied Windows runtime.
    using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(60));
    while (!worker.HasExited && !File.Exists(Path.Combine(root, "ready")))
    {
        await Task.Delay(20, deadline.Token);
    }
    if (worker.HasExited)
    {
        var exitCode = await worker.WaitForExitAsync();
        await drain.WaitAsync(deadline.Token);
        throw new InvalidOperationException($"Worker failed with exit code {exitCode}.");
    }
    var usage = broker.GetUsage(identity);
    Console.WriteLine($"Worker RPC and submitted IR read the same private state. Total bytes read {usage.BytesRead}.");
    store.Revoke(identity.Id);
    await worker.WaitForExitAsync(deadline.Token);
    await drain.WaitAsync(deadline.Token);
    await server.CloseAsync(deadline.Token);
    Console.WriteLine("Revocation stopped the live worker and closed its RPC peer.");
    try
    {
        await service.ExecuteAsync(readKernel);
        throw new InvalidOperationException("Stale IR submission succeeded.");
    }
    catch (UnauthorizedAccessException)
    {
        Console.WriteLine("Policy revoked. Stale submission denied.");
    }
    foreach (var entry in audit.Snapshot())
    {
        Console.WriteLine($"{entry.Identity.Id} v{entry.PolicyVersion} {entry.Operation} {entry.Resource} {entry.Reason}");
    }
}
finally
{
    DeleteWhenReleased(directory);
}
return 0;

// The directory holds the runtime copy the worker ran from. Windows keeps an exited process's image file in use
// for a moment (its teardown and any antivirus scan finish on their own time), and deleting it then is refused.
static void DeleteWhenReleased(DirectoryInfo directory)
{
    for (var attempt = 0; ; attempt++)
    {
        try
        {
            directory.Delete(recursive: true);
            return;
        }
        catch (Exception ex) when (attempt < 100 && ex is IOException or UnauthorizedAccessException)
        {
            Thread.Sleep(100);
        }
    }
}

static async Task<int> RunWorkerAsync(string sentinel, int port, string endpoint)
{
    var input = Console.OpenStandardInput();
    var output = Console.OpenStandardOutput();
    var auth = WorkerIpcAuthenticator.FromToken(Environment.GetEnvironmentVariable("DOTBOXD_WORKER_AUTH")!);
    var challenge = await WorkerIpcProtocol.ReadChallengeAsync(input);
    await WorkerIpcProtocol.WriteProofAsync(output, auth.CreateProof(challenge));

    var reachedHost = await CanConnectAsync(new IPEndPoint(IPAddress.Loopback, port));
    var reachedManagement = OperatingSystem.IsLinux() &&
        await CanConnectAsync(new UnixDomainSocketEndPoint(endpoint));
    if (Environment.GetEnvironmentVariable("DOTBOXD_HOST_SENTINEL") is not null ||
        File.Exists(sentinel) || (OperatingSystem.IsLinux() && File.Exists("/etc/passwd")) ||
        reachedHost || reachedManagement)
    {
        return 2;
    }

    var client = RpcPeer.Over(new WorkerRpcChannel(input, output), new MessagePackRpcSerializer(),
        new RpcPeerOptions { RejectInboundCalls = true }).Start();
    var proxy = client.Get<IWorkerCapabilities>();
    await proxy.WriteAsync("state.txt", "worker state");
    if (await proxy.ReadAsync("state.txt") != "worker state")
        return 3;
    var binary = new byte[] { 0, 1, 127, 255 };
    await proxy.WriteBytesAsync("state.bin", binary);
    var binaryRoundTrip = await proxy.ReadBytesAsync("state.bin");
    if (!binary.SequenceEqual(binaryRoundTrip))
        return 3;
    if (await proxy.GetAsync("https://127.0.0.1/resource") != "broker response")
        return 4;
    if (await proxy.ExecuteAsync(readKernel) != "worker state")
        return 5;
    try
    {
        await proxy.ReadAsync("../other-plugin.txt");
        return 6;
    }
    catch (RemoteServiceException)
    {
        await proxy.WriteAsync("ready", "ok");
        await Task.Delay(Timeout.InfiniteTimeSpan);
        return 7;
    }
}

static async Task<bool> CanConnectAsync(EndPoint address)
{
    using var timeout = new CancellationTokenSource(TimeSpan.FromMilliseconds(250));
    try
    {
        // Under a Windows Less Privileged AppContainer even socket creation is refused.
        using var socket = new Socket(address.AddressFamily, SocketType.Stream, ProtocolType.Unspecified);
        await socket.ConnectAsync(address, timeout.Token);
        return true;
    }
    catch (SocketException)
    {
        return false;
    }
    catch (OperationCanceledException)
    {
        return false;
    }
}

static async Task RequireChannelDeniedAsync(WorkerProcess worker, CapabilitySession session)
{
    try
    {
        await using var unexpected = worker.OpenRpcChannel(session);
        throw new InvalidOperationException("The worker channel allowed a foreign or duplicate claim.");
    }
    catch (WorkerAuthenticationException)
    {
        // Only the session used during startup can claim the channel, and only once.
    }
}

static string FindDotnetHost()
{
    var path = Environment.GetEnvironmentVariable("PATH") ?? string.Empty;
    foreach (var directory in path.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
    {
        var candidate = Path.Combine(directory, OperatingSystem.IsWindows() ? "dotnet.exe" : "dotnet");
        if (File.Exists(candidate))
        {
            return File.ResolveLinkTarget(candidate, returnFinalTarget: true)?.FullName ?? candidate;
        }
    }

    throw new InvalidOperationException("The dotnet host was not found in PATH.");
}

// Copies dotnet.exe, hostfxr and the running Microsoft.NETCore.App into a host-owned directory.
static string CopyWindowsRuntime(string destination)
{
    var framework = Path.GetDirectoryName(typeof(object).Assembly.Location)!;
    var dotnetRoot = Path.GetFullPath(Path.Combine(framework, "..", "..", ".."));
    var trees = new[]
    {
        (Path.Combine(dotnetRoot, "host", "fxr"), Path.Combine(destination, "host", "fxr")),
        (framework, Path.Combine(destination, "shared", "Microsoft.NETCore.App", Path.GetFileName(framework)))
    };
    foreach (var (source, target) in trees)
    {
        foreach (var file in Directory.EnumerateFiles(source, "*", SearchOption.AllDirectories))
        {
            var copy = Path.Combine(target, Path.GetRelativePath(source, file));
            Directory.CreateDirectory(Path.GetDirectoryName(copy)!);
            File.Copy(file, copy);
        }
    }

    var host = Path.Combine(destination, "dotnet.exe");
    File.Copy(Path.Combine(dotnetRoot, "dotnet.exe"), host);
    return host;
}
