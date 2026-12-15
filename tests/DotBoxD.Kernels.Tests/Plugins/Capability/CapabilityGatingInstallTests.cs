using DotBoxD.Kernels.Model;
using DotBoxD.Kernels.Policies;
using DotBoxD.Kernels.Sandbox;

namespace DotBoxD.Kernels.Tests.Plugins.Capability;

/// <summary>
/// End-to-end capability gating at install: a kernel that needs a concrete capability
/// (FireDamageKernel uses ctx.Messages.Send → host.message.write) installs under a wildcard grant that
/// authorizes it (host.* covers host.message.write), and fails closed when no grant authorizes it.
/// </summary>
public sealed class CapabilityGatingInstallTests
{
    [Fact]
    public async Task Wildcard_grant_authorizes_a_kernel_needing_a_concrete_capability()
    {
        using var server = DotBoxD.Plugins.PluginServer.Create(defaultPolicy: WildcardHostPolicy());

        var kernel = await server.InstallAsync(FireDamagePluginPackage.Create());

        // Installed only because the wildcard host.* grant authorized host.message.write — GrantLogging
        // alone never grants it.
        Assert.Equal((string?)"fire-damage", (string?)kernel.Manifest.PluginId);
    }

    [Fact]
    public async Task Missing_capability_denies_install_fail_closed()
    {
        using var server = DotBoxD.Plugins.PluginServer.Create(defaultPolicy: LoggingOnlyPolicy());

        await Assert.ThrowsAnyAsync<Exception>(
            async () => await server.InstallAsync(FireDamagePluginPackage.Create()).AsTask());
    }

    [Fact]
    public async Task SharedPolicyRevokeRemovesInstalledKernelAndRejectsStaleInstall()
    {
        var package = FireDamagePluginPackage.Create();
        var store = new DotBoxD.Capabilities.CapabilityPolicyStore();
        var identity = new DotBoxD.Capabilities.PluginIdentity(package.Manifest.PluginId, package.Module.Version.ToString());
        var ids = package.Module.CapabilityRequests.Select(request => request.Id)
            .Concat(package.Manifest.RequiredCapabilities)
            .Concat(["kernel.install", "kernel.execute", "event.subscribe", RuntimeCapabilityIds.Async])
            .Distinct(StringComparer.Ordinal).ToArray();
        var requests = ids.Select(id => new DotBoxD.Capabilities.CapabilityRequest(id));
        var grants = ids.Select(id => new DotBoxD.Capabilities.CapabilityGrant(id)).ToArray();
        var shared = store.Publish(identity, requests, grants);
        var policy = WildcardHostPolicy() with
        {
            PluginIdentity = identity,
            PolicyVersion = shared.Version,
            CapabilityPolicy = shared
        };
        using var server = DotBoxD.Plugins.PluginServer.Create(defaultPolicy: policy);
        using var lease = store.OpenSession(identity);
        using var session = server.CreateSession(lease.Session);
        var kernel = await session.InstallAsync(package);
        Assert.NotEmpty(kernel.Manifest.Subscriptions);
        Assert.True(server.Kernels.TryGet(identity.Id, out _));

        Assert.True(store.Revoke(identity.Id));
        Assert.True(kernel.IsRevoked);
        Assert.False(server.Kernels.TryGet(identity.Id, out _));
        await Assert.ThrowsAsync<SandboxValidationException>(() => session.InstallAsync(package).AsTask());

        var restricted = store.Publish(identity, requests, grants.Where(grant => grant.Id != "event.subscribe"));
        var restrictedPolicy = policy with { CapabilityPolicy = restricted, PolicyVersion = restricted.Version };
        using var restrictedLease = store.OpenSession(identity);
        using var restrictedSession = server.CreateSession(restrictedLease.Session);
        await Assert.ThrowsAsync<SandboxValidationException>(() => restrictedSession.InstallAsync(package, restrictedPolicy).AsTask());
    }

    private static SandboxPolicy WildcardHostPolicy()
        => SandboxPolicyBuilder.Create()
            .GrantLogging()
            .Grant("host.*", new { }, SandboxEffect.HostStateWrite | SandboxEffect.Audit)
            .Grant(RuntimeCapabilityIds.Async, new { }, SandboxEffect.Concurrency)
            .WithFuel(100_000)
            .WithMaxHostCalls(1_000)
            .WithWallTime(TimeSpan.FromSeconds(10))
            .Build();

    private static SandboxPolicy LoggingOnlyPolicy()
        => SandboxPolicyBuilder.Create()
            .GrantLogging()
            .WithFuel(100_000)
            .WithMaxHostCalls(1_000)
            .WithWallTime(TimeSpan.FromSeconds(10))
            .Build();
}
