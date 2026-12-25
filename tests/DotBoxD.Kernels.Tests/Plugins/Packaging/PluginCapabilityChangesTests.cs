using System.Security.Cryptography;
using DotBoxD.Capabilities;
using DotBoxD.Kernels.Tests.Plugins.Rpc;
using DotBoxD.Plugins;
using DotBoxD.Plugins.Packaging;

namespace DotBoxD.Kernels.Tests.Plugins.Packaging;

public sealed class PluginCapabilityChangesTests
{
    [Fact]
    public void Lists_are_sorted_distinct_and_split_by_kind()
    {
        var previous = Package(["read", "old"], ["Cpu"], new HookSubscriptionManifest("Damage", "K"));
        var next = Package(
            ["write", "read", "alpha", "write"],
            ["Cpu", "HostStateWrite"],
            new HookSubscriptionManifest("Damage", "K") { LocalTerminal = true },
            new HookSubscriptionManifest("Chat", "K") { ResultLocalTerminal = true });

        var changes = PluginCapabilityChanges.Compare(previous, next);

        Assert.True(changes.RequiresAdditionalPermission);
        Assert.Equal(["alpha", "write"], changes.Capabilities.Added);
        Assert.Equal(["old"], changes.Capabilities.Removed);
        Assert.Equal(["read"], changes.Capabilities.Unchanged);
        Assert.Equal(["HostStateWrite"], changes.Effects.Added);
        Assert.Equal(["Chat"], changes.Events.Added);
        Assert.Equal(["Damage"], changes.Events.Unchanged);
        Assert.Equal(["Chat", "Damage"], changes.CallbackEvents.Added);
    }

    [Fact]
    public void Each_kind_of_addition_alone_requires_permission_and_removals_do_not()
    {
        var subscription = new HookSubscriptionManifest("Damage", "K");
        var baseline = Package(["read"], ["Cpu"], subscription);

        Assert.False(Requires(baseline, baseline));
        Assert.False(Requires(baseline, Package([], [])));
        Assert.True(Requires(baseline, Package(["read", "write"], ["Cpu"], subscription)));
        Assert.True(Requires(baseline, Package(["read"], ["Cpu", "Audit"], subscription)));
        Assert.True(Requires(baseline, Package(["read"], ["Cpu"], subscription, new HookSubscriptionManifest("Chat", "K"))));
        Assert.True(Requires(baseline, Package(["read"], ["Cpu"], subscription with { LocalTerminal = true })));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Starting_to_answer_an_observed_event_requires_permission(bool callback)
    {
        var observed = new HookSubscriptionManifest("Damage", "K") { LocalTerminal = callback };
        var answered = new HookSubscriptionManifest("Damage", "K")
        {
            ResultType = "DamageResult",
            ResultLocalTerminal = callback
        };

        var changes = PluginCapabilityChanges.Compare(Package([], [], observed), Package([], [], answered));

        Assert.Equal(["Damage"], changes.ResultEvents.Added);
        Assert.Empty(changes.CallbackEvents.Added);
        Assert.True(changes.RequiresAdditionalPermission);
    }

    [Fact]
    public void Module_requests_the_manifest_omits_are_reported()
    {
        var previous = Package([], []);
        var next = previous with
        {
            Module = previous.Module with { CapabilityRequests = [new("file.read", null)] }
        };

        Assert.Equal(["file.read"], PluginCapabilityChanges.Compare(previous, next).Capabilities.Added);
    }

    [Fact]
    public void Different_plugins_cannot_be_compared()
    {
        var package = Package([], []);
        var other = package with { Manifest = package.Manifest with { PluginId = "other" } };

        Assert.Throws<ArgumentException>(() => PluginCapabilityChanges.Compare(package, other));
    }

    [Fact]
    public async Task Verified_identity_installs_under_a_shared_policy_and_compares_with_the_installed_kernel()
    {
        using var key = RSA.Create(2048);
        var trust = new PluginTrustPolicy(
            [new PluginPublisherKey("example.dev", Convert.ToBase64String(key.ExportSubjectPublicKeyInfo()))]);
        var verified = trust.Verify(
            PluginArtifactSigning.Sign(RpcKernelTestPackages.MonsterKiller(), "example.dev", key));
        using var store = new CapabilityPolicyStore();
        string[] approved = [.. verified.Package.Manifest.RequiredCapabilities, "kernel.install", "kernel.execute"];
        var policy = store.Publish(
            verified.Identity,
            approved.Select(id => new DotBoxD.Capabilities.CapabilityRequest(id)),
            approved.Select(id => new DotBoxD.Capabilities.CapabilityGrant(id)));
        using var server = PluginServer.Create(
            configureHost: RpcKernelTestPackages.AddKillBinding, defaultPolicy: RpcKernelTestPackages.KillPolicy());
        using var lease = store.OpenSession(verified.Identity);
        using var session = server.CreateSession(lease.Session);

        var kernel = await session.InstallServerExtensionAsync(
            verified.Package,
            RpcKernelTestPackages.KillPolicy() with
            {
                PluginIdentity = policy.Identity,
                PolicyVersion = policy.Version,
                CapabilityPolicy = policy
            });

        Assert.False(PluginCapabilityChanges.Compare(kernel.Package, verified.Package).RequiresAdditionalPermission);
    }

    private static bool Requires(PluginPackage previous, PluginPackage next)
        => PluginCapabilityChanges.Compare(previous, next).RequiresAdditionalPermission;

    private static PluginPackage Package(
        string[] capabilities, string[] effects, params HookSubscriptionManifest[] subscriptions)
    {
        var package = FireDamagePluginPackage.Create();
        return package with
        {
            Manifest = package.Manifest with
            {
                RequiredCapabilities = capabilities,
                Effects = effects,
                Subscriptions = subscriptions
            },
            Module = package.Module with { CapabilityRequests = [] }
        };
    }
}
