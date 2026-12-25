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

    [Fact]
    public async Task WildcardCapabilityGrantAuthorizesAllHttpBrokerChecks()
    {
        var identity = new PluginIdentity("network-wildcard.plugin", "1.0.0");
        var authority = "127.0.0.1";
        var policy = new SharedCapabilityPolicy(
            identity,
            1,
            new[]
            {
                new SharedCapabilityRequest("net.http.get"),
                new SharedCapabilityRequest("net.http.get.ipLiteral"),
                new SharedCapabilityRequest("net.http.get.privateNetwork"),
            },
            new[] { new SharedCapabilityGrant("net.http.*", authority, new[] { "get" }) });
        var session = new CapabilitySession(identity, 1);
        var context = new CapabilityBrokerContext(session, policy, new CapabilityResourceLimits());
        using var invoker = new SafeInMemoryHttpMessageInvoker("brokered");
        using var broker = new CapabilityBroker(invoker);

        Assert.True(CapabilityAuthorizer.AllowsOperation(policy, session, "net.http.get"));
        Assert.True(CapabilityAuthorizer.AllowsOperation(policy, session, "net.http.get.ipLiteral"));
        Assert.True(CapabilityAuthorizer.AllowsOperation(policy, session, "net.http.get.privateNetwork"));

        var response = await broker.GetHttpAsync(context, new Uri("https://127.0.0.1/resource"));

        Assert.Equal("brokered", System.Text.Encoding.UTF8.GetString(response.Body));
    }
}

public sealed class CapabilityHttpAuthorityCanonicalizationTests
{
    public static TheoryData<string, string, bool> Cases()
    {
        var longS = ((char)0x017F).ToString();
        var dotlessI = ((char)0x0131).ToString();
        var uUmlaut = ((char)0x00FC).ToString();
        return new TheoryData<string, string, bool>
        {
            { "api.example.com:443", "https://api.example.com/state", true },
            { "api.example.com", "https://api.example.com:443/state", true },
            { "API.Example.COM", "https://api.example.com/state", true },
            { "api.example.com", "https://API.EXAMPLE.COM/state", true },
            { "api.example.com", "https://api.example.com:8443/state", false },
            { "api.example.com:8443", "https://api.example.com:8443/state", true },
            { "b" + uUmlaut + "cher.example", "https://xn--bcher-kva.example/state", true },
            { "xn--bcher-kva.example", "https://b" + uUmlaut + "cher.example/state", true },
            { "api.example.com.", "https://api.example.com/state", false },
            { "api.example.com", "https://api.example.com./state", false },
            // UTS-46 folds the long s to "s": both spellings resolve the same DNS name.
            { "api.secure.example", "https://api." + longS + "ecure.example/state", true },
            // The dotless i is a distinct label; a case-insensitive Unicode comparison must not merge them.
            { "link.example", "https://l" + dotlessI + "nk.example/state", false },
            { "l" + dotlessI + "nk.example", "https://link.example/state", false },
            { "[0:0:0:0:0:0:0:1]:443", "https://[::1]/state", true },
            { "[fe80::1%25eth0]", "https://[fe80::1]/state", false },
            { "user@api.example.com", "https://api.example.com/state", false }
        };
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void BrokerAndSafeHttpCanonicalizeGrantAndRequestTheSameWay(string grant, string uri, bool expected)
    {
        var identity = new PluginIdentity("authority", "1");
        var policy = new SharedCapabilityPolicy(identity, 1, [new SharedCapabilityRequest("net.http.get")],
            [new SharedCapabilityGrant("net.http.get", grant, ["get"])]);
        var target = new Uri(uri);

        Assert.Equal(expected, CapabilityHttpBrokerPolicy.Granted(policy, new CapabilitySession(identity, 1), "net.http.get", target));
        Assert.Equal(expected, SafeHttpUriAudit.MatchesAllowedAuthority(new SafeHttpAllowedAuthorityIndex([grant]), target));
        Assert.Equal(expected, SafeHttpUriAudit.MatchesAllowedAuthority(grant, target));
    }

    [Fact]
    public async Task ExplicitDefaultPortGrantAllowsBrokeredRequest()
    {
        var identity = new PluginIdentity("authority-port", "1");
        var grants = new[]
        {
            new SharedCapabilityGrant("net.http.get", "127.0.0.1:443", ["get"]),
            new SharedCapabilityGrant("net.http.get.ipLiteral", "127.0.0.1:443", ["get"]),
            new SharedCapabilityGrant("net.http.get.privateNetwork", "127.0.0.1:443", ["get"])
        };
        var audit = new CapabilityAuditBuffer();
        var context = new CapabilityBrokerContext(new CapabilitySession(identity, 1),
            new SharedCapabilityPolicy(identity, 1, grants.Select(g => new SharedCapabilityRequest(g.Id)), grants),
            new CapabilityResourceLimits(), audit);
        using var invoker = new SafeInMemoryHttpMessageInvoker("ok");
        using var broker = new CapabilityBroker(invoker);

        var response = await broker.GetHttpAsync(context, new Uri("https://127.0.0.1/state"));

        Assert.Equal("ok", System.Text.Encoding.UTF8.GetString(response.Body));
        Assert.Equal("127.0.0.1", Assert.Single(audit.Snapshot()).Resource);
    }
}
