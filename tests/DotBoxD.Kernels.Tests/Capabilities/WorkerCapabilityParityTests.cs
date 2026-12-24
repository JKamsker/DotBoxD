using DotBoxD.Capabilities;
using DotBoxD.Codecs.MessagePack;
using DotBoxD.Kernels.Model;
using DotBoxD.Kernels.Sandbox;
using DotBoxD.Kernels.Serialization.Json.Hosting;
using DotBoxD.Pushdown.Services.Capabilities;
using DotBoxD.Services.Exceptions;
using DotBoxD.Services.Peer;
using DotBoxD.Services.Testing;
using Grant = DotBoxD.Capabilities.CapabilityGrant;
using Request = DotBoxD.Capabilities.CapabilityRequest;

namespace DotBoxD.Kernels.Tests.Capabilities;

public sealed class WorkerCapabilityParityTests : IDisposable
{
    private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory("broker-");
    private readonly CapabilityPolicyStore _store = new();
    private readonly PluginIdentity _identity = new("parity", "1");
    private readonly CapabilitySessionLease _lease;
    private readonly CapabilityBrokerContext _context;
    private readonly CapabilityAuditBuffer _audit = new(8);
    private readonly CapabilityBroker _broker = new();
    private readonly WorkerCapabilities _service;

    public WorkerCapabilityParityTests()
    {
        Grant[] grants =
        [
            new("kernel.execute", "worker", ["execute"]),
            new("broker.read", "worker", ["read"]),
            new("broker.write", "worker", ["write"]),
            new("file.read", Path.Combine(_root.FullName, "data.txt"), ["read"]),
            new("file.write", _root.FullName + "/*", ["write"]),
            new("dotboxd.runtime.async")
        ];
        var policy = _store.Publish(_identity, grants.Select(g => new Request(g.Id)), grants);
        _lease = _store.OpenSession(_identity);
        _context = new CapabilityBrokerContext(
            _lease.Session,
            policy,
            new CapabilityResourceLimits(MaxBytesWritten: 128, MaxStoredFiles: 1),
            _audit);
        _service = new WorkerCapabilities(_context, _broker, _root.FullName);
    }

    [Theory]
    [InlineData(ExecutionMode.Interpreted)]
    [InlineData(ExecutionMode.Compiled)]
    public async Task BothModesEnforceTheSameSessionAndChargeTheSameBroker(ExecutionMode mode)
    {
        await _service.WriteAsync("data.txt", "hello");
        Assert.Equal("hello", await _service.ReadAsync("data.txt"));
        using var host = SandboxHost.Create(builder =>
        {
            builder.UseCompilerIfAvailable();
            foreach (var binding in _service.CreateBindings())
                builder.AddBinding(binding);
        });
        var module = await host.ImportJsonAsync(Module("data.txt"));
        var plan = await host.PrepareAsync(module, _service.CreateSandboxPolicy());
        var options = new SandboxExecutionOptions { Mode = mode, AllowFallbackToInterpreter = false };
        var missing = await host.ExecuteAsync(plan, "main", SandboxValue.Unit, options);
        Assert.False(missing.Succeeded);
        var authenticated = options with { CapabilitySession = _lease.Session };
        var result = await host.ExecuteAsync(plan, "main", SandboxValue.Unit, authenticated);
        Assert.True(result.Succeeded, result.Error?.ToString());
        Assert.Equal(mode, result.ActualMode);
        Assert.Equal("hello", Assert.IsType<StringValue>(result.Value).Value);
        Assert.Equal(10, _broker.GetUsage(_identity).BytesRead);
        using var foreign = _store.OpenSession(_identity);
        var mismatch = await host.ExecuteAsync(plan, "main", SandboxValue.Unit,
            authenticated with { CapabilitySession = foreign.Session });
        Assert.False(mismatch.Succeeded);
        Assert.True(_store.Revoke(_identity.Id));
        var stale = await host.ExecuteAsync(plan, "main", SandboxValue.Unit, authenticated);
        Assert.False(stale.Succeeded);
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => _service.ReadAsync("data.txt"));
        Assert.Equal(10, _broker.GetUsage(_identity).BytesRead);
    }

    [Fact]
    public async Task DeniedResourcesAndUnknownCallsDoNotReturnDataOrExposePaths()
    {
        await _service.WriteAsync("other.txt", "secret");
        await Assert.ThrowsAnyAsync<Exception>(() => _service.ReadAsync("other.txt"));
        await Assert.ThrowsAnyAsync<Exception>(() => _service.ExecuteAsync(Module("other.txt")));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => _service.ReadAsync("../other.txt"));
        await Assert.ThrowsAsync<SandboxValidationException>(() =>
            _service.ExecuteAsync(Module("data.txt").Replace("broker.read", "unregistered.read", StringComparison.Ordinal)));
        Assert.Equal(0, _broker.GetUsage(_identity).BytesRead);
        Assert.Equal(2, _audit.Snapshot().Count(entry => entry.Operation == "file.read" && !entry.Allowed));
        Assert.All(_audit.Snapshot(), entry => Assert.DoesNotContain(_root.FullName, entry.Resource, StringComparison.Ordinal));
    }

    [Fact]
    public async Task BinaryActionsAreIndependentOfTextActionsAcrossRpcAndIr()
    {
        var expected = new byte[] { 0, 1, 127, 255 };
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => _service.WriteBytesAsync("data.txt", expected));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => _service.ReadBytesAsync("data.txt"));

        var binaryGrants = _context.Policy.Grants.Select(grant => grant.Id switch
        {
            "broker.read" => new Grant(grant.Id, "worker", ["readBytes"]),
            "broker.write" => new Grant(grant.Id, "worker", ["writeBytes"]),
            _ => grant
        });
        var policy = _store.Publish(_identity, _context.Policy.Requested, binaryGrants);
        using var lease = _store.OpenSession(_identity);
        var service = new WorkerCapabilities(new CapabilityBrokerContext(lease.Session, policy, _context.Limits, _audit),
            _broker, _root.FullName);
        var (host, worker) = InMemoryRpcChannel.CreatePair();
        await using var server = RpcPeer.Over(host, new MessagePackRpcSerializer(), service.CreatePeerOptions())
            .Provide<IWorkerCapabilities>(service).Start();
        await using var client = RpcPeer.Over(worker, new MessagePackRpcSerializer()).Start();
        var proxy = client.Get<IWorkerCapabilities>();

        await proxy.WriteBytesAsync("data.txt", expected);
        Assert.Equal(expected, await proxy.ReadBytesAsync("data.txt"));
        await Assert.ThrowsAsync<InvalidDataException>(() => service.WriteBytesAsync("data.txt", new byte[129]));
        await Assert.ThrowsAsync<RemoteServiceException>(() => proxy.ReadAsync("data.txt"));
        await Assert.ThrowsAsync<RemoteServiceException>(() => proxy.WriteAsync("data.txt", "overwrite"));
        await Assert.ThrowsAsync<RemoteServiceException>(() => proxy.ExecuteAsync(Module("data.txt")));
        var usage = _broker.GetUsage(_identity);
        Assert.Equal(expected.Length, usage.BytesRead);
        Assert.Equal(expected.Length, usage.BytesWritten);
    }

    [Fact]
    public void PeerOptionsCarryTheUntrustedPeerLimits()
    {
        var options = _service.CreatePeerOptions();

        Assert.NotNull(options.MaxInboundDecodedElements);
        Assert.NotNull(options.MaxProtocolErrorsPerSecond);
        Assert.NotEqual(Timeout.InfiniteTimeSpan, options.InboundDrainTimeout);
        Assert.Same(_context.Session, options.InboundCapabilitySession);
    }

    [Fact]
    public async Task RpcAndSubmittedIrChargeTheSameResourceAndDenyTheSameUnlistedFile()
    {
        var (host, worker) = InMemoryRpcChannel.CreatePair();
        await using var server = RpcPeer.Over(host, new MessagePackRpcSerializer(), _service.CreatePeerOptions())
            .Provide<IWorkerCapabilities>(_service).Start();
        await using var client = RpcPeer.Over(worker, new MessagePackRpcSerializer()).Start();
        var proxy = client.Get<IWorkerCapabilities>();
        await proxy.WriteAsync("data.txt", "hello");
        Assert.Equal("hello", await proxy.ReadAsync("data.txt"));
        Assert.Equal(5, _broker.GetUsage(_identity).BytesRead);
        Assert.Equal("hello", await proxy.ExecuteAsync(Module("data.txt")));
        Assert.Equal(10, _broker.GetUsage(_identity).BytesRead);
        await File.WriteAllTextAsync(Path.Combine(_root.FullName, "other.txt"), "private");
        await Assert.ThrowsAsync<RemoteServiceException>(() => proxy.ReadAsync("other.txt"));
        await Assert.ThrowsAsync<RemoteServiceException>(() => proxy.ExecuteAsync(Module("other.txt")));
        Assert.Equal(10, _broker.GetUsage(_identity).BytesRead);
        Assert.Equal(2, _audit.Snapshot().Count(entry => entry.Operation == "file.read" && !entry.Allowed));
    }

    [Fact]
    public async Task RpcAndSubmittedIrShareHttpAuthorityAccountingAndRateBudget()
    {
        const string allowed = "https://127.0.0.1/resource?private=query";
        const string denied = "https://127.0.0.1:8080/resource?private=query";
        Grant[] grants =
        [
            new("kernel.execute", "worker", ["execute"]),
            new("dotboxd.runtime.async"),
            new("broker.get", "worker", ["get"]),
            new("net.http.get", "127.0.0.1", ["get"]),
            new("net.http.get.ipLiteral", "127.0.0.1", ["get"]),
            new("net.http.get.privateNetwork", "127.0.0.1", ["get"])
        ];
        var policy = _store.Publish(_identity, grants.Select(g => new Request(g.Id)), grants);
        using var lease = _store.OpenSession(_identity);
        var audit = new CapabilityAuditBuffer();
        var context = new CapabilityBrokerContext(lease.Session, policy, new(MaxHttpRequestsPerMinute: 2), audit);
        using var transport = new SafeInMemoryHttpMessageInvoker("approved");
        using var broker = new CapabilityBroker(transport);
        var service = new WorkerCapabilities(context, broker, _root.FullName);
        var (host, worker) = InMemoryRpcChannel.CreatePair();
        await using var server = RpcPeer.Over(host, new MessagePackRpcSerializer(), service.CreatePeerOptions())
            .Provide<IWorkerCapabilities>(service).Start();
        await using var client = RpcPeer.Over(worker, new MessagePackRpcSerializer()).Start();
        var proxy = client.Get<IWorkerCapabilities>();

        await Assert.ThrowsAsync<RemoteServiceException>(() => proxy.GetAsync(denied));
        await Assert.ThrowsAsync<RemoteServiceException>(() => proxy.ExecuteAsync(Module(denied, "broker.get")));
        Assert.Equal(new CapabilityUsage(), broker.GetUsage(_identity));
        Assert.Equal("approved", await proxy.GetAsync(allowed));
        var first = broker.GetUsage(_identity);
        Assert.True(first.BytesRead > 0 && first.BytesWritten > 0);
        Assert.Equal("approved", await proxy.ExecuteAsync(Module(allowed, "broker.get")));
        var both = broker.GetUsage(_identity);
        Assert.Equal(first.BytesRead * 2, both.BytesRead);
        Assert.Equal(first.BytesWritten * 2, both.BytesWritten);

        await Assert.ThrowsAsync<RemoteServiceException>(() => proxy.GetAsync(allowed));
        await Assert.ThrowsAsync<RemoteServiceException>(() => proxy.ExecuteAsync(Module(allowed, "broker.get")));
        Assert.Equal(both, broker.GetUsage(_identity));
        var decisions = audit.Snapshot().Where(entry => entry.Operation == "net.http.get").ToArray();
        Assert.Equal([false, false, true, true, false, false], decisions.Select(entry => entry.Allowed));
        Assert.All(decisions, entry => Assert.DoesNotContain("private", entry.Resource, StringComparison.Ordinal));
    }

    [Fact]
    public async Task ParallelWritersCannotOvercommitTheLastSlot()
    {
        var attempts = Enumerable.Range(0, 20).Select(async index =>
        {
            try
            {
                await _service.WriteAsync($"file{index}", "hello");
                return true;
            }
            catch (Exception)
            {
                return false;
            }
        });
        Assert.Single(await Task.WhenAll(attempts), success => success);
        Assert.Single(_root.GetFiles());
        Assert.Equal(8, _audit.Snapshot().Count);
    }

    [Fact]
    public async Task LeafReplacedWithSymlinkBeforeReadIsRejected()
    {
        if (!OperatingSystem.IsLinux())
            return;
        var leaf = Path.Combine(_root.FullName, "data.txt");
        await _service.WriteAsync("data.txt", "ok");
        using var swap = DotBoxD.Hosting.Capabilities.CapabilityStorageRoots.UseBeforeLeafAccessForTests(_ =>
        {
            File.Delete(leaf);
            File.CreateSymbolicLink(leaf, "/etc/passwd");
        });
        await Assert.ThrowsAnyAsync<Exception>(() => _service.ReadAsync("data.txt"));
        Assert.NotNull(new FileInfo(leaf).LinkTarget);
        Assert.Equal(0, _broker.GetUsage(_identity).BytesRead);
    }

    private static string Module(string name, string operation = "broker.read") => $$"""
        {
          "id": "reader", "version": "1.0.0",
          "capabilityRequests": [{ "id": "{{operation}}", "reason": "read state" }],
          "functions": [{
            "id": "main", "visibility": "entrypoint", "parameters": [], "returnType": "String",
            "body": [{ "op": "return", "value": { "call": "{{operation}}", "args": [{ "string": "{{name}}" }] } }]
          }]
        }
        """;

    public void Dispose()
    {
        _broker.Dispose();
        _lease.Dispose();
        _store.Dispose();
        _root.Delete(recursive: true);
    }
}
