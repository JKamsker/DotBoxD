using DotBoxD.Capabilities;
using DotBoxD.Kernels.Model;
using DotBoxD.Kernels.PluginIpc.Server.Abstractions;
using DotBoxD.Kernels.Policies;
using DotBoxD.Plugins;
using DotBoxD.Plugins.Inspection;
using Grant = DotBoxD.Capabilities.CapabilityGrant;
using Request = DotBoxD.Capabilities.CapabilityRequest;

namespace DotBoxD.Kernels.Tests.Plugins.Inspection;

// The permissions that the install itself needs from a shared capability policy.
public sealed partial class ExplainInstallTests
{
    [Fact]
    public async Task An_accepted_shared_policy_install_lists_every_permission_as_granted()
    {
        var inspection = await ExplainSharedAsync(missing: null);

        Assert.True(inspection.Accepted, string.Join("; ", inspection.Diagnostics));
        Assert.All(inspection.InstallPermissions, permission => Assert.True(permission.Allowed, permission.Detail));
        Assert.Equal(Permissions, inspection.InstallPermissions.Select(permission => permission.CapabilityId));
    }

    [Theory]
    [InlineData("kernel.install")]
    [InlineData("kernel.execute")]
    [InlineData("event.subscribe")]
    [InlineData("event.project")]
    [InlineData("event.callback")]
    public async Task A_shared_policy_denial_names_the_missing_install_permission(string missing)
    {
        var inspection = await ExplainSharedAsync(missing);

        Assert.False(inspection.Accepted);
        var denied = Assert.Single(inspection.InstallPermissions, permission => !permission.Allowed);
        Assert.Equal(missing, denied.CapabilityId);
        Assert.Equal(CapabilityDenialReason.NotRequested, denied.Reason);
    }

    [Fact]
    public async Task A_package_of_another_version_than_the_policy_is_named()
    {
        var package = ProjectingPackage();
        var inspection = await ExplainSharedAsync(
            missing: null, package with { Module = package.Module with { Version = new SemVersion(2, 0, 0) } });

        Assert.False(inspection.Accepted);
        Assert.All(inspection.InstallPermissions, permission =>
        {
            Assert.Equal(CapabilityDenialReason.IdentityMismatch, permission.Reason);
            Assert.Contains("version '2.0.0', but the policy is for 'projected' version '1.0.0'", permission.Detail, StringComparison.Ordinal);
        });
    }

    [Fact]
    public async Task A_package_of_another_plugin_is_named_when_the_grants_are_scoped()
    {
        var shared = new CapabilityPolicy(
            Identity,
            1,
            Permissions.Select(id => new Request(id)).ToArray(),
            Permissions.Select(id => new Grant(id, Identity.Id)).ToArray());
        using var server = PluginServer.Create(
            defaultPolicy: SandboxPolicyBuilder.Create().WithCapabilityPolicy(shared).WithFuel(100_000).Build());
        using var session = server.CreateSession(new CapabilitySession(Identity, 1));
        var package = ProjectingPackage();

        var inspection = await session.ExplainInstallAsync(package with
        {
            Manifest = package.Manifest with { PluginId = "other" },
            Module = package.Module with
            {
                Id = "other",
                Metadata = new Dictionary<string, string>(package.Module.Metadata) { ["pluginId"] = "other" }
            }
        });

        Assert.Contains(inspection.Diagnostics, diagnostic => diagnostic.Code == "E-POLICY-ID");
        Assert.All(
            inspection.InstallPermissions,
            permission => Assert.Equal(CapabilityDenialReason.IdentityMismatch, permission.Reason));
    }

    [Fact]
    public async Task A_shared_policy_without_a_session_is_named()
    {
        using var store = new CapabilityPolicyStore();
        using var server = PluginServer.Create(defaultPolicy: SharedPolicy(store, missing: null));

        var inspection = await server.ExplainInstallAsync(ProjectingPackage());

        Assert.False(inspection.Accepted);
        Assert.All(
            inspection.InstallPermissions,
            permission => Assert.Equal(CapabilityDenialReason.SessionMissing, permission.Reason));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("kernel.install")]
    [InlineData("kernel.execute")]
    [InlineData("event.subscribe")]
    [InlineData("event.project")]
    [InlineData("event.callback")]
    public async Task Scoped_grants_are_explained_with_the_resource_and_action_of_the_install(string? misplaced)
    {
        var grants = Permissions.Select(id => new Grant(
            id,
            id == misplaced ? "elsewhere" : id.StartsWith("kernel.", StringComparison.Ordinal) ? Identity.Id : DamageEventAdapter.Instance.EventName,
            [id.Split('.')[1]]));
        var package = ProjectingPackage();
        using var store = new CapabilityPolicyStore();
        using var server = PluginServer.Create(defaultPolicy: SharedPolicy(store, Permissions, grants));
        using var lease = store.OpenSession(Identity);
        using var session = server.CreateSession(lease.Session);

        var inspection = await session.ExplainInstallAsync(package);

        Assert.Equal(misplaced is null, inspection.Accepted);
        Assert.All(inspection.InstallPermissions, permission => Assert.Equal(
            permission.CapabilityId == misplaced ? CapabilityDenialReason.ResourceNotGranted : CapabilityDenialReason.None,
            permission.Reason));
        var failure = await Record.ExceptionAsync(() => session.InstallAsync(package).AsTask());
        Assert.Equal(misplaced is null, failure is null);
    }

    [Fact]
    public async Task A_permission_that_is_requested_but_not_granted_is_named()
    {
        using var store = new CapabilityPolicyStore();
        using var server = PluginServer.Create(defaultPolicy: SharedPolicy(
            store, Permissions, Permissions.Where(id => id != "kernel.install").Select(id => new Grant(id))));
        using var lease = store.OpenSession(Identity);
        using var session = server.CreateSession(lease.Session);

        var inspection = await session.ExplainInstallAsync(ProjectingPackage());

        var denied = Assert.Single(inspection.InstallPermissions, permission => !permission.Allowed);
        Assert.Equal(("kernel.install", CapabilityDenialReason.NotGranted), (denied.CapabilityId, denied.Reason));
    }

    [Theory]
    [InlineData(false, false, 3)]
    [InlineData(true, false, 5)]
    [InlineData(false, true, 5)]
    public async Task Only_callback_subscriptions_need_the_project_and_callback_permissions(bool local, bool resultLocal, int count)
    {
        var package = ProjectingPackage();
        var subscription = package.Manifest.Subscriptions[0] with { LocalTerminal = local, ResultLocalTerminal = resultLocal };

        var inspection = await ExplainSharedAsync(
            missing: null, package with { Manifest = package.Manifest with { Subscriptions = [subscription] } });

        Assert.Equal(Permissions.Take(count), inspection.InstallPermissions.Select(permission => permission.CapabilityId));
    }
}
