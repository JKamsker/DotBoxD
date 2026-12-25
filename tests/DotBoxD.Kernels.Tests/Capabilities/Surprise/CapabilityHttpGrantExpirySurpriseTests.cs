using System.Text;
using DotBoxD.Capabilities;
using SharedCapabilityGrant = DotBoxD.Capabilities.CapabilityGrant;
using SharedCapabilityPolicy = DotBoxD.Capabilities.CapabilityPolicy;
using SharedCapabilityRequest = DotBoxD.Capabilities.CapabilityRequest;
using SharedPluginIdentity = DotBoxD.Capabilities.PluginIdentity;

namespace DotBoxD.Kernels.Tests.Capabilities;

public sealed class CapabilityHttpGrantExpirySurpriseTests
{
    [Theory]
    [InlineData("net.http.get")]
    [InlineData("net.http.get.ipLiteral")]
    [InlineData("net.http.get.privateNetwork")]
    public async Task HttpResponseDoesNotCompleteAfterARequiredGrantExpires(string expiring)
    {
        var identity = new SharedPluginIdentity("http-expiry.plugin", "1");
        var audit = new CapabilityAuditBuffer();
        using var invoker = new SafeInMemoryHttpMessageInvoker("late", responseDelay: TimeSpan.FromSeconds(20));
        using var broker = new CapabilityBroker(invoker, audit);

        var expiresAt = DateTimeOffset.UtcNow.AddSeconds(4);
        var grants = new[] { "net.http.get", "net.http.get.ipLiteral", "net.http.get.privateNetwork" }
            .Select(id => new SharedCapabilityGrant(id, "127.0.0.1", ["get"], id == expiring ? expiresAt : null))
            .ToArray();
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
