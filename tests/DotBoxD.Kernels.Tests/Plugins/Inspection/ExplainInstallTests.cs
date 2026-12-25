using DotBoxD.Capabilities;
using DotBoxD.Kernels.Model;
using DotBoxD.Kernels.PluginIpc.Server.Abstractions;
using DotBoxD.Kernels.Policies;
using DotBoxD.Kernels.Sandbox;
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
    private static readonly PluginIdentity Identity = new("projected", SemVersion.One.ToString());
    private static readonly SourceSpan Span = new(1, 1);
    private static readonly string[] Permissions =
        ["kernel.install", "kernel.execute", "event.subscribe", "event.project", "event.callback"];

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
    public async Task A_capability_that_only_the_manifest_requires_is_listed()
    {
        const string id = "event.read.secret";
        using var server = PluginServer.Create(defaultPolicy: PluginAddendumTestPolicies.LongWall());
        var package = FireDamagePluginPackage.Create();
        package = package with
        {
            Manifest = package.Manifest with { RequiredCapabilities = [.. package.Manifest.RequiredCapabilities, id] },
            Module = package.Module with
            {
                Metadata = new Dictionary<string, string>(package.Module.Metadata) { ["dotboxd.requiredCapabilities"] = id }
            }
        };
        var failure = await Assert.ThrowsAsync<SandboxValidationException>(() => server.InstallAsync(package).AsTask());

        var inspection = await server.ExplainInstallAsync(package);

        Assert.Equal(failure.Diagnostics, inspection.Diagnostics);
        var denied = Assert.Single(inspection.Capabilities, capability => !capability.Decision.Allowed);
        Assert.Equal(id, denied.Decision.CapabilityId);
        Assert.Equal(CapabilityDenialReason.NotGranted, denied.Decision.Reason);
        Assert.True(denied.Required);
        Assert.False(denied.Requested);
        Assert.Empty(denied.Bindings);
    }

    [Fact]
    public async Task A_rejected_server_extension_reports_the_install_diagnostics()
    {
        using var server = PluginServer.Create(configureHost: RpcKernelTestPackages.AddKillBinding);
        var package = RpcKernelTestPackages.MonsterKiller();
        var failure = await Assert.ThrowsAsync<SandboxValidationException>(
            () => server.InstallServerExtensionAsync(package).AsTask());

        Assert.Equal(failure.Diagnostics, (await server.ExplainInstallAsync(package)).Diagnostics);
    }

    [Fact]
    public async Task A_server_extension_is_explained_with_its_own_checks()
    {
        using var server = PluginServer.Create(
            configureHost: RpcKernelTestPackages.AddKillBinding, defaultPolicy: RpcKernelTestPackages.KillPolicy());

        var inspection = await server.ExplainInstallAsync(RpcKernelTestPackages.MonsterKiller());

        Assert.True(inspection.Accepted, string.Join("; ", inspection.Diagnostics));
    }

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
    public async Task A_live_setting_default_beyond_the_policy_limit_is_rejected_like_the_install()
    {
        var policy = SandboxPolicyBuilder.Create().GrantLogging().WithFuel(100_000).WithMaxStringLength(16).Build();
        using var server = PluginServer.Create(defaultPolicy: policy);
        var package = ProjectingPackage();
        package = package with
        {
            Manifest = package.Manifest with
            {
                LiveSettings = [new LiveSettingDefinition("tag", "string", new string('x', 17), null, null)]
            },
            Module = package.Module with
            {
                Functions = [.. package.Module.Functions.Select(function => function with
                {
                    Parameters = [.. function.Parameters, new Parameter("tag", SandboxType.String)]
                })]
            }
        };
        var failure = await Assert.ThrowsAsync<SandboxValidationException>(() => server.InstallAsync(package).AsTask());

        var inspection = await server.ExplainInstallAsync(package);

        Assert.Equal("DBXK023", Assert.Single(failure.Diagnostics).Code);
        Assert.False(inspection.Accepted);
        Assert.Equal(failure.Diagnostics, inspection.Diagnostics);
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
    [InlineData("function")]
    [InlineData("call")]
    [InlineData("subscription")]
    [InlineData("event")]
    [InlineData("plugin id")]
    public async Task A_malformed_package_reports_the_install_diagnostics(string defect)
    {
        var package = Break(ProjectingPackage(), defect);
        using var store = new CapabilityPolicyStore();
        using var server = PluginServer.Create(defaultPolicy: SharedPolicy(store, missing: null));
        using var lease = store.OpenSession(Identity);
        using var session = server.CreateSession(lease.Session);
        var failure = await Assert.ThrowsAsync<SandboxValidationException>(() => session.InstallAsync(package).AsTask());

        var inspection = await session.ExplainInstallAsync(package);

        Assert.False(inspection.Accepted);
        Assert.Equal(failure.Diagnostics, inspection.Diagnostics);
    }

    private static async Task<KernelInspection> ExplainSharedAsync(string? missing, PluginPackage? package = null)
    {
        using var store = new CapabilityPolicyStore();
        using var server = PluginServer.Create(defaultPolicy: SharedPolicy(store, missing));
        using var lease = store.OpenSession(Identity);
        using var session = server.CreateSession(lease.Session);
        return await session.ExplainInstallAsync(package ?? ProjectingPackage());
    }

    private static SandboxPolicy SharedPolicy(CapabilityPolicyStore store, string? missing)
    {
        Grant[] grants = [.. Permissions.Where(id => id != missing).Select(id => new Grant(id))];
        var shared = store.Publish(Identity, grants.Select(grant => new Request(grant.Id)), grants);
        return SandboxPolicyBuilder.Create().WithCapabilityPolicy(shared).WithFuel(100_000).Build();
    }

    private static PluginPackage Break(PluginPackage package, string defect)
    {
        var (manifest, module) = (package.Manifest, package.Module);
        var call = new ExpressionStatement(new CallExpression(null!, [], null, Span), Span);
        return defect switch
        {
            "function" => package with { Module = module with { Functions = [.. module.Functions, null!] } },
            "call" => package with
            {
                Module = module with { Functions = [.. module.Functions.Select(function => function with { Body = [call, .. function.Body] })] }
            },
            "subscription" => package with { Manifest = manifest with { Subscriptions = [null!] } },
            "event" => package with
            {
                Manifest = manifest with { Subscriptions = [manifest.Subscriptions[0] with { Event = null! }] }
            },
            _ => package with { Manifest = manifest with { PluginId = null! } }
        };
    }

    // A local-terminal subscription needs every install permission there is.
    private static PluginPackage ProjectingPackage()
    {
        var adapter = DamageEventAdapter.Instance;
        var manifest = new PluginManifest(Identity.Id, $"IEventKernel<{adapter.EventName}>", ExecutionMode.Interpreted,
            ["Cpu"], [], [new HookSubscriptionManifest(adapter.EventName, "Projected") { LocalTerminal = true, ProjectedType = "int" }]);
        var module = new SandboxModule(Identity.Id, SemVersion.One, SemVersion.One, [],
            [
                new SandboxFunction("ShouldHandle", true, adapter.Parameters, SandboxType.Bool,
                    [new ReturnStatement(new LiteralExpression(SandboxValue.FromBool(true), Span), Span)]),
                new SandboxFunction("Handle", true, adapter.Parameters, SandboxType.I32,
                    [new ReturnStatement(new VariableExpression("e_Amount", Span), Span)])
            ],
            new Dictionary<string, string>
            {
                ["callbackSubscriptionId"] = "callback",
                ["kernel"] = "Projected",
                ["pluginId"] = Identity.Id
            });
        return PluginPackage.Create(manifest, module, new KernelEntrypoints("ShouldHandle", "Handle"));
    }
}
