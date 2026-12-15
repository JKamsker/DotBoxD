using DotBoxD.Capabilities;
using DotBoxD.Hosting.Capabilities;
using static DotBoxD.Kernels.Tests.Capabilities.StorageLinkTestSupport;
using Grant = DotBoxD.Capabilities.CapabilityGrant;
using Request = DotBoxD.Capabilities.CapabilityRequest;
using SharedPolicy = DotBoxD.Capabilities.CapabilityPolicy;

namespace DotBoxD.Kernels.Tests.Capabilities;

/// <summary>Audit outcomes distinguish denials, failures, cancellation and timeouts without leaking details.</summary>
public sealed class CapabilityBrokerOutcomeTests : IDisposable
{
    private static readonly Uri Target = new("https://127.0.0.1/state?secret=hidden");
    private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory("broker-outcome-");
    private readonly CapabilityStorageRootRegistry _roots = new();

    [Fact]
    public async Task StorageOutcomesAreClassified()
    {
        var audit = new CapabilityAuditBuffer();
        using var broker = new CapabilityBroker(null, audit, _roots);
        var context = Context("outcome.storage", _root.FullName, audit: audit);

        await Assert.ThrowsAnyAsync<IOException>(() => broker.ReadFileAsync(context, Path.Combine(_root.FullName, "missing.txt")).AsTask());
        await Assert.ThrowsAsync<CapabilityStorageException>(() =>
            broker.ReadFileAsync(context, Path.Combine(Path.GetTempPath(), "elsewhere.txt")).AsTask());
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            broker.WriteFileAsync(context, Path.Combine(_root.FullName, "c.txt"), "x"u8.ToArray(), cancelled.Token).AsTask());

        var reasons = audit.Snapshot().Select(entry => entry.Reason).ToArray();
        Assert.Equal("failed", reasons[0]);
        Assert.StartsWith("denied: ", reasons[1], StringComparison.Ordinal);
        Assert.Equal("cancelled", reasons[2]);
        Assert.All(audit.Snapshot(), entry =>
        {
            Assert.False(entry.Allowed);
            Assert.Equal("[private]", entry.Resource);
            Assert.DoesNotContain(_root.FullName, entry.Reason, StringComparison.OrdinalIgnoreCase);
        });
    }

    [Fact]
    public async Task HttpOutcomesAreClassified()
    {
        var audit = new CapabilityAuditBuffer();
        using var slow = new SafeInMemoryHttpMessageInvoker("slow", responseDelay: TimeSpan.FromSeconds(5));
        using var broker = new CapabilityBroker(slow, audit, _roots);

        // A private address without the privateNetwork grant is a policy denial raised during DNS checks.
        await Assert.ThrowsAnyAsync<Exception>(() =>
            broker.GetHttpAsync(HttpContext(audit, privateNetwork: false), Target).AsTask());
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => broker.GetHttpAsync(
            HttpContext(audit, limits: new CapabilityResourceLimits(OperationTimeout: TimeSpan.FromMilliseconds(50))), Target).AsTask());
        using var cancellation = new CancellationTokenSource(TimeSpan.FromMilliseconds(50));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            broker.GetHttpAsync(HttpContext(audit), Target, cancellation.Token).AsTask());

        Assert.Equal(["denied: resource policy", "timed out", "cancelled"], audit.Snapshot().Select(entry => entry.Reason));
        Assert.All(audit.Snapshot(), entry => Assert.Equal("127.0.0.1", entry.Resource));
    }

    [Fact]
    public async Task FailingAuditSinkDoesNotMaskTheOperationResult()
    {
        using var broker = new CapabilityBroker(null, new ThrowingSink(), _roots);
        var context = Context("outcome.sink", _root.FullName);
        var path = Path.Combine(_root.FullName, "a.txt");

        await broker.WriteFileAsync(context, path, "ok"u8.ToArray());
        Assert.Equal("ok"u8.ToArray(), await broker.ReadFileAsync(context, path));
        await Assert.ThrowsAsync<CapabilityStorageException>(() =>
            broker.ReadFileAsync(context, Path.Combine(_root.FullName, "CON")).AsTask());
        await Assert.ThrowsAsync<CapabilityHttpException>(() =>
            broker.GetHttpAsync(context, new Uri("http://example.com/")).AsTask());
    }

    [Fact]
    public async Task HttpAndStorageShareOneConcurrencyLimit()
    {
        using var slow = new SafeInMemoryHttpMessageInvoker("slow", responseDelay: TimeSpan.FromMilliseconds(500));
        using var broker = new CapabilityBroker(slow, null, _roots);
        var limits = new CapabilityResourceLimits(MaxConcurrentOperations: 1);
        var http = broker.GetHttpAsync(HttpContext(null, limits: limits, pluginId: "outcome.shared"), Target).AsTask();
        var storage = Context("outcome.shared", _root.FullName, limits);
        Assert.Equal(1, broker.GetUsage(storage.Session.Identity).ActiveOperations);

        await Assert.ThrowsAsync<CapabilityStorageException>(() =>
            broker.WriteFileAsync(storage, Path.Combine(_root.FullName, "a.txt"), "x"u8.ToArray()).AsTask());
        await http;
        await broker.WriteFileAsync(storage, Path.Combine(_root.FullName, "a.txt"), "x"u8.ToArray());
        Assert.Equal(0, broker.GetUsage(storage.Session.Identity).ActiveOperations);
    }

    [Fact]
    public async Task GrantExpiryIsRecheckedAfterWaitingForTheScopeLock()
    {
        using var broker = new CapabilityStorageBroker(null, null, _roots);
        var holder = Context("outcome.expiry", _root.FullName);
        var expiring = Context("outcome.expiry", _root.FullName, expiresAt: DateTimeOffset.UtcNow.AddMilliseconds(400));
        using var entered = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        Task first;
        using (CapabilityStorageRoots.UseBeforeLeafAccessForTests(_ =>
               {
                   entered.Set();
                   release.Wait(TimeSpan.FromSeconds(10));
               }))
        {
            first = Task.Run(() => broker.WriteAsync(holder, Path.Combine(_root.FullName, "first.txt"), "1"u8.ToArray(), default).AsTask());
        }

        Assert.True(entered.Wait(TimeSpan.FromSeconds(10)));
        var second = broker.WriteAsync(expiring, Path.Combine(_root.FullName, "second.txt"), "2"u8.ToArray(), default).AsTask();
        await Task.Delay(700);
        release.Set();
        await first;

        await Assert.ThrowsAsync<CapabilityStorageException>(() => second);
        Assert.False(File.Exists(Path.Combine(_root.FullName, "second.txt")));
    }

    private static CapabilityBrokerContext HttpContext(
        ICapabilityAuditSink? audit, bool privateNetwork = true, CapabilityResourceLimits? limits = null, string pluginId = "outcome.http")
    {
        var identity = new PluginIdentity(pluginId, "1");
        var grants = new List<Grant> { new("net.http.get", "127.0.0.1", ["get"]), new("net.http.get.ipLiteral", "127.0.0.1", ["get"]) };
        if (privateNetwork)
            grants.Add(new Grant("net.http.get.privateNetwork", "127.0.0.1", ["get"]));
        return new CapabilityBrokerContext(new CapabilitySession(identity, 1),
            new SharedPolicy(identity, 1, grants.Select(grant => new Request(grant.Id)), grants), limits ?? new CapabilityResourceLimits(), audit);
    }

    public void Dispose() => _root.Delete(recursive: true);

    private sealed class ThrowingSink : ICapabilityAuditSink
    {
        public void Record(CapabilityAuditEvent auditEvent) => throw new InvalidOperationException("sink down");
    }
}
