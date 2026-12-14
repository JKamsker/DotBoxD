using DotBoxD.Capabilities;
using SharedCapabilityGrant = DotBoxD.Capabilities.CapabilityGrant;
using SharedCapabilityPolicy = DotBoxD.Capabilities.CapabilityPolicy;
using SharedCapabilityRequest = DotBoxD.Capabilities.CapabilityRequest;

namespace DotBoxD.Kernels.Tests.Capabilities;

public sealed class CapabilityHttpAuthorityTests
{
    [Fact]
    public async Task GrantsFollowDnsCaseRules()
    {
        var identity = new PluginIdentity("network-case.plugin", "1.0.0");
        var authority = "LOCALHOST";
        var policy = new SharedCapabilityPolicy(
            identity,
            1,
            new[]
            {
                new SharedCapabilityRequest("net.http.get"),
                new SharedCapabilityRequest("net.http.get.ipLiteral"),
                new SharedCapabilityRequest("net.http.get.privateNetwork"),
            },
            new[]
            {
                new SharedCapabilityGrant("net.http.get", authority, new[] { "get" }),
                new SharedCapabilityGrant("net.http.get.ipLiteral", authority, new[] { "get" }),
                new SharedCapabilityGrant("net.http.get.privateNetwork", authority, new[] { "get" }),
            });
        var context = new CapabilityBrokerContext(new CapabilitySession(identity, 1), policy, new CapabilityResourceLimits());
        using var invoker = new SafeInMemoryHttpMessageInvoker("brokered");
        using var broker = new CapabilityBroker(invoker);

        var response = await broker.GetHttpAsync(context, new Uri("https://localhost/resource"));

        Assert.Equal("brokered", System.Text.Encoding.UTF8.GetString(response.Body));
    }
}
