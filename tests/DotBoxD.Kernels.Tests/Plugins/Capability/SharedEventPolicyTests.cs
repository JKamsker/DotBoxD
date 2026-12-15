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

    [Theory]
    [InlineData("event.subscribe")]
    [InlineData("event.project")]
    [InlineData("event.callback")]
    public async Task WrongEventScopeDeniesInstallation(string permission)
    {
        using var store = new CapabilityPolicyStore();
        using var server = PluginServer.Create(defaultPolicy: Publish(store, permission));
        await Assert.ThrowsAsync<SandboxValidationException>(() => server.InstallAsync(Package()).AsTask());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task RevocationCancelsPendingPushAndUnwiresSubscription(bool replace)
    {
        using var store = new CapabilityPolicyStore();
        using var server = PluginServer.Create(defaultPolicy: Publish(store));
        var kernel = await server.InstallAsync(Package());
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
        var identity = new PluginIdentity(PluginId, SemVersion.One.ToString());
        var shared = store.Publish(identity, grants.Select(g => new DotBoxD.Capabilities.CapabilityRequest(g.Id)), grants);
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
}
