using System.Text;
using DotBoxD.Capabilities;
using SharedCapabilityGrant = DotBoxD.Capabilities.CapabilityGrant;
using SharedCapabilityPolicy = DotBoxD.Capabilities.CapabilityPolicy;
using SharedCapabilityRequest = DotBoxD.Capabilities.CapabilityRequest;
using SharedPluginIdentity = DotBoxD.Capabilities.PluginIdentity;

namespace DotBoxD.Kernels.Tests.Capabilities;

public sealed class CapabilityHttpGrantExpirySurpriseTests
{
    [Fact]
    public async Task HttpResponseDoesNotCompleteAfterTheGrantExpires()
    {
        var identity = new SharedPluginIdentity("http-expiry.plugin", "1");
        var audit = new CapabilityAuditBuffer();
        using var invoker = new SafeInMemoryHttpMessageInvoker("late", responseDelay: TimeSpan.FromSeconds(20));
        using var broker = new CapabilityBroker(invoker, audit);

        var grants = new SharedCapabilityGrant[]
        {
            new("net.http.get", "127.0.0.1", ["get"], DateTimeOffset.UtcNow.AddSeconds(1)),
            new("net.http.get.ipLiteral", "127.0.0.1", ["get"]),
            new("net.http.get.privateNetwork", "127.0.0.1", ["get"])
        };
        var policy = new SharedCapabilityPolicy(
            identity,
            1,
            grants.Select(grant => new SharedCapabilityRequest(grant.Id)),
            grants);
        var context = new CapabilityBrokerContext(new CapabilitySession(identity, 1), policy,
            new CapabilityResourceLimits(OperationTimeout: TimeSpan.FromSeconds(30)), audit);

        var failure = await Record.ExceptionAsync(() => broker.GetHttpAsync(
            context, new Uri("https://127.0.0.1/resource")).AsTask());

        Assert.IsAssignableFrom<OperationCanceledException>(failure);
        var entry = Assert.Single(audit.Snapshot());
        Assert.False(entry.Allowed);
        Assert.Equal("expired", entry.Reason);
        Assert.True(entry.BytesWritten >= Encoding.UTF8.GetByteCount("https://127.0.0.1/resource"));
    }
}
