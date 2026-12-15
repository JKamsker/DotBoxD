using DotBoxD.Capabilities;
using DotBoxD.Kernels.Model;
using DotBoxD.Kernels.PluginIpc.Server.Abstractions;
using DotBoxD.Kernels.Policies;
using DotBoxD.Kernels.Sandbox;
using DotBoxD.Plugins;
using Grant = DotBoxD.Capabilities.CapabilityGrant;

namespace DotBoxD.Kernels.Tests.Plugins.Capability;

public sealed class SharedEventPolicyTests
{
    private const string PluginId = "projected";
    private const string CallbackId = "callback";
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);
    private static readonly DamageEventAdapter Adapter = DamageEventAdapter.Instance;
    private static readonly PluginIdentity Identity = new(PluginId, SemVersion.One.ToString());

    [Theory]
    [InlineData("event.subscribe")]
    [InlineData("event.project")]
    [InlineData("event.callback")]
    public async Task WrongEventScopeDeniesInstallation(string permission)
    {
        using var store = new CapabilityPolicyStore();
        using var server = PluginServer.Create(defaultPolicy: Publish(store, permission));
        using var lease = store.OpenSession(Identity);
        using var session = server.CreateSession(lease.Session);
        await Assert.ThrowsAsync<SandboxValidationException>(() => session.InstallAsync(Package()).AsTask());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task RevocationCancelsPendingPushAndUnwiresSubscription(bool replace)
    {
        using var store = new CapabilityPolicyStore();
        using var server = PluginServer.Create(defaultPolicy: Publish(store));
        using var lease = store.OpenSession(Identity);
        using var session = server.CreateSession(lease.Session);
        var kernel = await session.InstallAsync(Package());
        var started = new TaskCompletionSource<CancellationToken>(TaskCreationOptions.RunContinuationsAsynchronously);
        var pipeline = server.Subscriptions.On(Adapter);
        pipeline.UseProjecting(kernel, CallbackId, async (_, _, token) =>
        {
            started.TrySetResult(token);
            await Task.Delay(Timeout, token);
        });

        var damage = new DamageEvent("fire", 150, "target-1");
        server.Subscriptions.Publish(damage);
        var pending = pipeline.LastQueuedDelivery!;
        var callbackToken = await started.Task.WaitAsync(Timeout);
        Assert.False(callbackToken.IsCancellationRequested);
        if (replace)
            Publish(store, "event.callback");
        else
            Assert.True(store.Revoke(PluginId));

        Assert.True(callbackToken.IsCancellationRequested);
        await pending.WaitAsync(Timeout);
        Assert.True(kernel.IsRevoked);
        Assert.False(server.Kernels.TryGet(PluginId, out _));
        server.Subscriptions.Publish(damage);
        Assert.Same(pending, pipeline.LastQueuedDelivery);
    }

    [Fact]
    public async Task DirectDeliveryOfAnEventTheManifestDoesNotDeclareIsDenied()
    {
        using var store = new CapabilityPolicyStore();
        Grant[] grants =
        [
            new("kernel.install", PluginId, ["install"]),
            new("kernel.execute", PluginId, ["execute"]),
            new("event.subscribe", "*", ["subscribe"])
        ];
        var shared = store.Publish(Identity, grants.Select(g => new DotBoxD.Capabilities.CapabilityRequest(g.Id)), grants);
        using var server = PluginServer.Create(
            defaultPolicy: SandboxPolicyBuilder.Create().WithCapabilityPolicy(shared).WithFuel(100_000).Build());
        using var lease = store.OpenSession(Identity);
        using var session = server.CreateSession(lease.Session);
        var kernel = await session.InstallAsync(PlainPackage());
        var damage = new DamageEvent("fire", 150, "target-1");

        await kernel.HandleAsync(Adapter, damage);
        // Adapter validation and the delivery permission check both reject an undeclared event.
        await Assert.ThrowsAnyAsync<Exception>(
            () => kernel.HandleAsync(new RenamedAdapter("UndeclaredEvent"), damage).AsTask());
        Assert.False(kernel.IsRevoked);
    }

    [Fact]
    public async Task EventGrantExpiryStopsLaterDeliveries()
    {
        using var store = new CapabilityPolicyStore();
        Grant[] grants =
        [
            new("kernel.install", PluginId, ["install"]),
            new("kernel.execute", PluginId, ["execute"]),
            new("event.subscribe", Adapter.EventName, ["subscribe"], DateTimeOffset.UtcNow.AddMilliseconds(400))
        ];
        var shared = store.Publish(Identity, grants.Select(g => new DotBoxD.Capabilities.CapabilityRequest(g.Id)), grants);
        using var server = PluginServer.Create(
            defaultPolicy: SandboxPolicyBuilder.Create().WithCapabilityPolicy(shared).WithFuel(100_000).Build());
        using var lease = store.OpenSession(Identity);
        using var session = server.CreateSession(lease.Session);
        var kernel = await session.InstallAsync(PlainPackage());
        var damage = new DamageEvent("fire", 150, "target-1");

        await kernel.HandleAsync(Adapter, damage);
        await Task.Delay(TimeSpan.FromMilliseconds(600));

        await Assert.ThrowsAnyAsync<Exception>(() => kernel.HandleAsync(Adapter, damage).AsTask());
        Assert.True(kernel.IsRevoked);
    }

    private static SandboxPolicy Publish(CapabilityPolicyStore store, string? wrongScope = null)
    {
        string Scope(string id) => id == wrongScope ? "other-event" : Adapter.EventName;
        Grant[] grants =
        [
            new("kernel.install", PluginId, ["install"]),
            new("kernel.execute", PluginId, ["execute"]),
            new("event.subscribe", Scope("event.subscribe"), ["subscribe"]),
            new("event.project", Scope("event.project"), ["project"]),
            new("event.callback", Scope("event.callback"), ["callback"])
        ];
        var shared = store.Publish(Identity, grants.Select(g => new DotBoxD.Capabilities.CapabilityRequest(g.Id)), grants);
        return SandboxPolicyBuilder.Create().WithCapabilityPolicy(shared).WithFuel(100_000).WithWallTime(Timeout).Build();
    }

    private static PluginPackage Package()
    {
        const string kernel = "ProjectedKernel";
        var span = new SourceSpan(1, 1);
        var manifest = new PluginManifest(PluginId, $"IEventKernel<{Adapter.EventName}>", ExecutionMode.Interpreted,
            ["Cpu"], [], [new HookSubscriptionManifest(Adapter.EventName, kernel) { LocalTerminal = true, ProjectedType = "int" }]);
        var module = new SandboxModule(PluginId, SemVersion.One, SemVersion.One, [],
            [
                new SandboxFunction("ShouldHandle", true, Adapter.Parameters, SandboxType.Bool,
                    [new ReturnStatement(new LiteralExpression(SandboxValue.FromBool(true), span), span)]),
                new SandboxFunction("Handle", true, Adapter.Parameters, SandboxType.I32,
                    [new ReturnStatement(new VariableExpression("e_Amount", span), span)])
            ],
            new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["callbackSubscriptionId"] = CallbackId,
                ["kernel"] = kernel,
                ["pluginId"] = PluginId
            });
        return PluginPackage.Create(manifest, module, new KernelEntrypoints("ShouldHandle", "Handle"));
    }

    private static PluginPackage PlainPackage()
    {
        var span = new SourceSpan(1, 1);
        var manifest = new PluginManifest(PluginId, $"IEventKernel<{Adapter.EventName}>", ExecutionMode.Interpreted,
            ["Cpu"], [], [new HookSubscriptionManifest(Adapter.EventName, "PlainKernel")]);
        var module = new SandboxModule(PluginId, SemVersion.One, SemVersion.One, [],
            [
                new SandboxFunction("ShouldHandle", true, Adapter.Parameters, SandboxType.Bool,
                    [new ReturnStatement(new LiteralExpression(SandboxValue.FromBool(true), span), span)]),
                new SandboxFunction("Handle", true, Adapter.Parameters, SandboxType.Unit,
                    [new ReturnStatement(new LiteralExpression(SandboxValue.Unit, span), span)])
            ],
            new Dictionary<string, string>(StringComparer.Ordinal) { ["kernel"] = "PlainKernel", ["pluginId"] = PluginId });
        return PluginPackage.Create(manifest, module, new KernelEntrypoints("ShouldHandle", "Handle"));
    }

    private sealed class RenamedAdapter(string eventName) : IPluginEventAdapter<DamageEvent>
    {
        public string EventName => eventName;

        public IReadOnlyList<Parameter> Parameters => Adapter.Parameters;

        public IReadOnlyList<SandboxValue> ToSandboxValues(DamageEvent e) => Adapter.ToSandboxValues(e);
    }
}
