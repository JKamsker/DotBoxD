using DotBoxD.Capabilities;
using DotBoxD.Kernels.Bindings;
using DotBoxD.Kernels.Model;
using DotBoxD.Kernels.Policies;
using DotBoxD.Kernels.Sandbox;
using KernelCapabilityGrant = DotBoxD.Kernels.CapabilityGrant;
using SharedCapabilityGrant = DotBoxD.Capabilities.CapabilityGrant;
using SharedCapabilityPolicy = DotBoxD.Capabilities.CapabilityPolicy;
using SharedCapabilityRequest = DotBoxD.Capabilities.CapabilityRequest;

namespace DotBoxD.Kernels.Tests.Policy;

public sealed class PluginCapabilityPolicyTests
{
    [Fact]
    public void BuilderCarriesIdentityAndVersionIntoThePolicyHash()
    {
        var identity = new PluginIdentity("media.plugin", "1.0.0");
        var basePolicy = SandboxPolicyBuilder.Create().Build();
        var pluginPolicy = SandboxPolicyBuilder.Create()
            .ForPlugin(identity)
            .WithPolicyVersion(7)
            .Build();

        Assert.Equal(identity, pluginPolicy.PluginIdentity);
        Assert.Equal(7, pluginPolicy.PolicyVersion);
        Assert.NotEqual(basePolicy.Hash, pluginPolicy.Hash);
    }

    [Fact]
    public void SharedCapabilityPolicyAuthorizesIRResourcesWithTheHostSession()
    {
        var identity = new PluginIdentity("ir.plugin", "1.0.0");
        var shared = new SharedCapabilityPolicy(
            identity,
            4,
            new[] { new SharedCapabilityRequest("file.read") },
            new[] { new SharedCapabilityGrant("file.read", "private/*", new[] { "read" }) });
        var policy = new SandboxPolicy(
            "ir-plugin",
            SandboxEffect.FileRead,
            new[]
            {
                new KernelCapabilityGrant("file.read", new Dictionary<string, string> { ["root"] = "/tmp" })
            },
            new ResourceLimits(),
            PluginIdentity: identity,
            PolicyVersion: shared.Version)
        {
            CapabilityPolicy = shared
        };
        using var context = new SandboxContext(
            SandboxRunId.New(),
            policy,
            new ResourceMeter(policy.ResourceLimits),
            new BindingRegistry([]),
            new InMemoryAuditSink(),
            CancellationToken.None,
            capabilitySession: new CapabilitySession(identity, shared.Version));

        Assert.True(context.AuthorizeCapability("file.read", "private/data.txt", "read").Allowed);
        Assert.False(context.AuthorizeCapability("file.read", "other/data.txt", "read").Allowed);
    }

    [Fact]
    public void SharedCapabilitySessionRevocationCancelsIRContextOperations()
    {
        var identity = new PluginIdentity("revoked.ir.plugin", "1.0.0");
        var shared = new SharedCapabilityPolicy(
            identity,
            1,
            new[] { new SharedCapabilityRequest("file.read") },
            new[] { new SharedCapabilityGrant("file.read", "*", new[] { "read" }) });
        using var cancellation = new CancellationTokenSource();
        using var context = new SandboxContext(
            SandboxRunId.New(),
            new SandboxPolicy("revoked", SandboxEffect.FileRead, Array.Empty<KernelCapabilityGrant>(), new ResourceLimits())
            {
                CapabilityPolicy = shared
            },
            new ResourceMeter(new ResourceLimits()),
            new BindingRegistry([]),
            new InMemoryAuditSink(),
            CancellationToken.None,
            capabilitySession: new CapabilitySession(identity, 1, cancellation.Token));

        cancellation.Cancel();

        Assert.Throws<OperationCanceledException>(() => context.Checkpoint());
    }
}
