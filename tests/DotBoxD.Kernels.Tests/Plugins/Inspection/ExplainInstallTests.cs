using DotBoxD.Capabilities;
using DotBoxD.Kernels.Model;
using DotBoxD.Kernels.Tests._TestSupport;
using DotBoxD.Kernels.Tests.Plugins.Rpc;
using DotBoxD.Plugins;
using DotBoxD.Plugins.Inspection;
using DotBoxD.Plugins.Runtime;
using Grant = DotBoxD.Capabilities.CapabilityGrant;
using Request = DotBoxD.Capabilities.CapabilityRequest;

namespace DotBoxD.Kernels.Tests.Plugins.Inspection;

public sealed class ExplainInstallTests
{
    [Fact]
    public async Task An_accepted_package_is_explained_without_installing_it()
    {
        using var server = PluginServer.Create(defaultPolicy: PluginAddendumTestPolicies.LongWall());
        var package = FireDamagePluginPackage.Create();

        var inspection = await server.ExplainInstallAsync(package);

        Assert.True(inspection.Accepted);
        Assert.Empty(inspection.Diagnostics);
        Assert.All(inspection.Capabilities, capability => Assert.True(capability.Decision.Allowed, capability.Decision.Detail));
        Assert.False(server.Kernels.TryGet(package.Manifest.PluginId, out _));
        var execution = PluginInspection.ExplainExecution(inspection.Plan!, package.Entrypoints.Handle, new(), runCount: 100);
        Assert.Equal(ExecutionMode.Interpreted, execution.SelectedMode);
        Assert.Contains(PluginMessageBindings.SendBindingId, execution.Reason, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_denied_install_reports_the_install_diagnostics_and_the_denied_capability()
    {
        using var server = PluginServer.Create();
        var package = FireDamagePluginPackage.Create();
        var failure = await Assert.ThrowsAsync<SandboxValidationException>(() => server.InstallAsync(package).AsTask());

        var inspection = await server.ExplainInstallAsync(package);

        Assert.False(inspection.Accepted);
        Assert.Null(inspection.Plan);
        Assert.Equal(failure.Diagnostics, inspection.Diagnostics);
        var denied = Assert.Single(
            inspection.Capabilities, capability => capability.Decision.CapabilityId == PluginMessageBindings.CapabilityId);
        Assert.Equal(CapabilityDenialReason.NotGranted, denied.Decision.Reason);
        Assert.Equal([PluginMessageBindings.SendBindingId], denied.Bindings);
    }

    [Fact]
    public async Task A_server_extension_is_explained_with_its_own_checks()
    {
        using var server = PluginServer.Create(
            configureHost: RpcKernelTestPackages.AddKillBinding, defaultPolicy: RpcKernelTestPackages.KillPolicy());

        var inspection = await server.ExplainInstallAsync(RpcKernelTestPackages.MonsterKiller());

        Assert.True(inspection.Accepted, string.Join("; ", inspection.Diagnostics));
    }

    [Theory]
    [InlineData("kernel.install", CapabilityDenialReason.NotRequested)]
    [InlineData("kernel.execute", CapabilityDenialReason.NotRequested)]
    [InlineData(null, CapabilityDenialReason.None)]
    public async Task A_shared_policy_denial_names_the_missing_install_permission(string? missing, CapabilityDenialReason reason)
    {
        var package = RpcKernelTestPackages.MonsterKiller();
        var identity = new PluginIdentity(package.Manifest.PluginId, package.Module.Version.ToString());
        Grant[] grants =
        [
            .. new[] { "kernel.install", "kernel.execute" }
                .Concat(package.Manifest.RequiredCapabilities)
                .Where(id => id != missing)
                .Select(id => new Grant(id))
        ];
        using var store = new CapabilityPolicyStore();
        var shared = store.Publish(identity, grants.Select(grant => new Request(grant.Id)), grants);
        var policy = RpcKernelTestPackages.KillPolicy() with
        {
            PluginIdentity = identity,
            PolicyVersion = shared.Version,
            CapabilityPolicy = shared
        };
        using var server = PluginServer.Create(configureHost: RpcKernelTestPackages.AddKillBinding, defaultPolicy: policy);
        using var lease = store.OpenSession(identity);
        using var session = server.CreateSession(lease.Session);

        var inspection = await session.ExplainInstallAsync(package);

        Assert.True(inspection.Accepted == missing is null, string.Join("; ", inspection.Diagnostics));
        Assert.Equal(
            missing is null ? [] : [missing],
            inspection.Capabilities.Where(capability => !capability.Decision.Allowed).Select(capability => capability.Decision.CapabilityId));
        Assert.All(
            inspection.Capabilities.Where(capability => !capability.Decision.Allowed),
            capability => Assert.Equal(reason, capability.Decision.Reason));

        var unbound = await server.ExplainInstallAsync(package);
        Assert.False(unbound.Accepted);
        Assert.Contains(unbound.Capabilities, capability => capability.Decision.Reason == CapabilityDenialReason.SessionMissing);
    }
}
