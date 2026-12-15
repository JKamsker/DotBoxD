using DotBoxD.Capabilities;
using Grant = DotBoxD.Capabilities.CapabilityGrant;
using Request = DotBoxD.Capabilities.CapabilityRequest;

namespace DotBoxD.Kernels.Tests.Capabilities;

public sealed class CapabilityHttpBudgetTests
{
    private static readonly Uri Target = new("https://127.0.0.1/State?secret=hidden");

    [Theory]
    [InlineData("https://127.0.0.1:8080/State")]
    [InlineData("https://user:password@127.0.0.1/State")]
    [InlineData("https://example.org/State")]
    public async Task AuthorityAndUserInfoAreCheckedBeforeDispatch(string url)
    {
        using var transport = new SafeInMemoryHttpMessageInvoker("ok");
        using var broker = new CapabilityBroker(transport);
        var audit = new CapabilityAuditBuffer();
        var context = Context(new(), audit);
        await Assert.ThrowsAsync<CapabilityHttpException>(() => broker.GetHttpAsync(context, new Uri(url)).AsTask());
        Assert.False(Assert.Single(audit.Snapshot()).Allowed);
        Assert.DoesNotContain("password", audit.Snapshot()[0].Resource, StringComparison.Ordinal);
        Assert.Equal(0, broker.GetUsage(context.Session.Identity).BytesWritten);
    }

    [Fact]
    public async Task RedirectOrCaseChangedFinalPathIsDenied()
    {
        using var redirect = new SafeInMemoryHttpMessageInvoker("ok", location: "https://127.0.0.1/other");
        using var changed = new SafeInMemoryHttpMessageInvoker("ok", finalRequestUri: "https://127.0.0.1/state?secret=hidden");
        foreach (var transport in new[] { redirect, changed })
        {
            using var broker = new CapabilityBroker(transport);
            await Assert.ThrowsAsync<CapabilityHttpException>(() => broker.GetHttpAsync(Context(new()), Target).AsTask());
        }
    }

    [Fact]
    public async Task RateConcurrencyAndByteLimitsCoverTheWholeOperation()
    {
        using var transport = new SafeInMemoryHttpMessageInvoker("response", responseDelay: TimeSpan.FromMilliseconds(200));
        using var broker = new CapabilityBroker(transport);
        var audit = new CapabilityAuditBuffer();
        var context = Context(new(MaxConcurrentOperations: 1, MaxHttpRequestsPerMinute: 1), audit);
        var first = broker.GetHttpAsync(context, Target).AsTask();
        Assert.Equal(1, broker.GetUsage(context.Session.Identity).ActiveOperations);
        await Assert.ThrowsAsync<CapabilityHttpException>(() => broker.GetHttpAsync(context, Target).AsTask());
        await first;
        await Assert.ThrowsAsync<CapabilityHttpException>(() => broker.GetHttpAsync(context, Target).AsTask());
        Assert.Equal(0, broker.GetUsage(context.Session.Identity).ActiveOperations);
        Assert.All(audit.Snapshot(), entry => Assert.Equal("127.0.0.1", entry.Resource));
        Assert.True(broker.GetUsage(context.Session.Identity).BytesWritten > 0);
        await Assert.ThrowsAsync<CapabilityHttpException>(() => broker.GetHttpAsync(Context(new(MaxBytesWritten: 1)), Target).AsTask());
        await Assert.ThrowsAsync<CapabilityHttpException>(() => broker.GetHttpAsync(Context(new(MaxBytesRead: 1)), Target).AsTask());
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            broker.GetHttpAsync(Context(new(OperationTimeout: TimeSpan.FromMilliseconds(10))), Target).AsTask());
    }

    private static CapabilityBrokerContext Context(CapabilityResourceLimits limits, CapabilityAuditBuffer? audit = null)
    {
        var identity = new PluginIdentity("network", "1");
        Grant[] grants =
        [
            new("net.http.get", "127.0.0.1", ["get"]),
            new("net.http.get.ipLiteral", "127.0.0.1", ["get"]),
            new("net.http.get.privateNetwork", "127.0.0.1", ["get"])
        ];
        return new CapabilityBrokerContext(new CapabilitySession(identity, 1),
            new CapabilityPolicy(identity, 1, grants.Select(g => new Request(g.Id)), grants), limits, audit);
    }
}
