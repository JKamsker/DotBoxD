using System.Reflection;
using DotBoxD.Kernels.Bindings;
using DotBoxD.Kernels.Model;
using DotBoxD.Kernels.Policies;
using DotBoxD.Kernels.Sandbox;
using DotBoxD.Plugins;
using DotBoxD.Plugins.Runtime;

namespace DotBoxD.Kernels.Tests.PluginAnalyzer.Runtime;

/// <summary>
/// An async <c>Select</c> that awaits the server's own calls through <c>ctx.World</c>. On a generated plugin server
/// both the lambda's parameter types and the <c>World</c> property are generator output, so the generator has to
/// understand the body without the compiler knowing either.
/// </summary>
public sealed class StatementSelectWorldTests
{
    private const string Lambda = """
        async (e, ctx) =>
                        {
                            var world = new List<string>();
                            var total = 0;
                            foreach (var tag in await ctx.World.GetTagsAsync(e.MonsterId))
                            {
                                var value = await ctx.World.GetValueAsync(tag);
                                if (value > 1)
                                {
                                    world.Add(tag);
                                    total += value;
                                }
                            }

                            return new Enriched(e.MonsterId, world, total + e.Distance);
                        }
        """;

    private const string GeneratedServerSource = $$"""
        using System.Collections.Generic;
        using System.Threading;
        using System.Threading.Tasks;
        using DotBoxD.Abstractions;
        using DotBoxD.Kernels.Sandbox;
        using DotBoxD.Services.Attributes;

        namespace WorldSample.Game
        {
            [RpcService]
            public interface ITagWorld
            {
                [HostBinding("host.probe.getTags", "probe.read.tags", SandboxEffect.Cpu | SandboxEffect.HostStateRead)]
                ValueTask<IReadOnlyList<string>> GetTagsAsync(string id);

                [HostBinding("host.probe.getValue", "probe.read.value", SandboxEffect.Cpu | SandboxEffect.HostStateRead)]
                ValueTask<int> GetValueAsync(string id);
            }
        }

        namespace WorldSample.Game.Ipc
        {
            public readonly record struct LiveSettingUpdate(string Name, string Value);

            public interface IGamePluginControlService : DotBoxD.Plugins.IServerExtensionWireClient
            {
                ValueTask<string> InstallPluginAsync(string packageJson, CancellationToken ct = default);
                ValueTask<string> InstallSubscriptionAsync(string packageJson, CancellationToken ct = default);
                ValueTask<string> InstallServerExtensionAsync(string packageJson, CancellationToken ct = default);
                ValueTask UpdateSettingsAsync(
                    string pluginId, LiveSettingUpdate[] updates, bool atomic = false, CancellationToken ct = default);
                ValueTask HoldUntilShutdownAsync(CancellationToken ct = default);
            }
        }

        namespace DotBoxD.Services.Generated
        {
            public static class DotBoxDGeneratedExtensions
            {
                public static WorldSample.Game.ITagWorld GetTagWorld(DotBoxD.Services.Peer.RpcPeer peer)
                    => throw new System.InvalidOperationException("not used");
            }
        }

        namespace WorldSample.Plugin
        {
            public sealed record Enriched(string Id, List<string> Kept, int Total);

            [GeneratePluginServer(Context = typeof(TagPluginContext))]
            public partial class TagPluginServer : WorldSample.Game.ITagWorld;

            public sealed partial class TagPluginContext;

            public static class Usage
            {
                public static void Configure(TagPluginServer server)
                {
                    server.Subscriptions.On<global::DotBoxD.Kernels.Tests.PluginAnalyzer.Runtime.ChainAggroEvent>()
                        .Where(e => e.Distance <= 5)
                        .Select({{Lambda}})
                        .RunLocal((enriched, ctx) => { });
                }
            }
        }
        """;

    [Fact]
    public async Task An_async_select_awaits_the_world_of_a_generated_plugin_server()
    {
        var assembly = HookChainRuntimeTestCompiler.Compile(GeneratedServerSource, enableInterceptors: true);
        var package = HookChainRuntimeTestCompiler.PackageFrom(assembly);

        Assert.Equal(["probe.read.tags", "probe.read.value"], package.Manifest.RequiredCapabilities.Order());
        Assert.Equal(new Expected("monster", "beta,gamma", 2 + 3 + 4), await RunAsync(package, assembly));
    }

    [Theory]
    [InlineData("=> server.Subscriptions.On<Ev.ChainAggroEvent>().Select({0}).RunLocal((x, ctx) => {{ }});")]
    [InlineData("{{ var stage = server.Subscriptions.On<Ev.ChainAggroEvent>().Select({0}); stage.RunLocal((x, ctx) => {{ }}); }}")]
    public async Task The_same_select_works_wherever_the_chain_is_written(string body)
    {
        var usage = "public static void Configure(TagPluginServer server) " + string.Format(
            System.Globalization.CultureInfo.InvariantCulture, body, Lambda);
        var start = GeneratedServerSource.IndexOf("public static void Configure", StringComparison.Ordinal);
        var source = "using Ev = global::DotBoxD.Kernels.Tests.PluginAnalyzer.Runtime;\n" +
            GeneratedServerSource[..start] + usage + " } }";

        var assembly = HookChainRuntimeTestCompiler.Compile(source, enableInterceptors: true);

        Assert.Equal(
            new Expected("monster", "beta,gamma", 2 + 3 + 4),
            await RunAsync(HookChainRuntimeTestCompiler.PackageFrom(assembly), assembly));
    }

    [Theory]
    [InlineData("Select<long>(async (e, ctx) => { return await ctx.World.GetValueAsync(e.MonsterId); })", "long", 3L)]
    [InlineData("Select<long>(async (e, ctx) => await ctx.World.GetValueAsync(e.MonsterId))", "long", 3L)]
    [InlineData("Select<long>((e, ctx) => { return e.Distance; })", "long", 4L)]
    [InlineData("Select<long>((e, ctx) => { return (e.Distance); })", "long", 4L)]
    [InlineData("Select<long>((e, ctx) => { long twice = (e.Distance + (e.Distance)); return twice; })", "long", 8L)]
    [InlineData("Select((e, ctx) => { return ctx.World.GetValueAsync(e.MonsterId); })", "int", 3)]
    [InlineData("Select((e, ctx) => { var id = \"beta\"; return (ctx.World.GetValueAsync(id)); })", "int", 2)]
    [InlineData("Select(async (e, ctx) => { await ctx.World.GetValueAsync(e.MonsterId); return nameof(ctx.World); })",
        "string", "World")]
    [InlineData("Select(async (e, ctx) => { return nameof(ctx.World.GetValueAsync) + nameof(e.Distance); })",
        "string", "GetValueAsyncDistance")]
    public async Task A_select_pushes_the_value_its_source_returns(string select, string type, object value)
    {
        var assembly = HookChainRuntimeTestCompiler.Compile(
            GeneratedServerSource.Replace($"Select({Lambda})", select, StringComparison.Ordinal),
            enableInterceptors: true);

        var package = HookChainRuntimeTestCompiler.PackageFrom(assembly);
        Assert.Equal(type, Assert.Single(package.Manifest.Subscriptions).ProjectedType);
        Assert.Equal(value, await PushAsync(package, assembly));
    }

    [Fact]
    public void One_awaited_call_needs_no_statement_body()
    {
        const string select = "async (e, ctx) => await ctx.World.GetValueAsync(e.MonsterId)";
        var assembly = HookChainRuntimeTestCompiler.Compile(
            GeneratedServerSource.Replace(Lambda, select, StringComparison.Ordinal),
            enableInterceptors: true);

        var package = HookChainRuntimeTestCompiler.PackageFrom(assembly);
        Assert.Equal("int", Assert.Single(package.Manifest.Subscriptions).ProjectedType);
        Assert.Equal(["probe.read.value"], package.Manifest.RequiredCapabilities);
    }

    private static async Task<Expected> RunAsync(PluginPackage package, Assembly assembly)
    {
        dynamic enriched = await PushAsync(package, assembly);
        return new Expected(enriched.Id, string.Join(",", (List<string>)enriched.Kept), enriched.Total);
    }

    private static async Task<object> PushAsync(PluginPackage package, Assembly assembly)
    {
        Exception? fault = null;
        byte[]? pushed = null;
        using var server = PluginServer.Create(
            new InMemoryPluginMessageSink(),
            configureHost: static builder => builder.AddBinding(Tags()).AddBinding(Value()),
            defaultPolicy: SandboxPolicyBuilder.Create()
                .Grant("probe.read.*", new { }, SandboxEffect.HostStateRead)
                .WithFuel(100_000)
                .WithMaxHostCalls(1_000)
                .Build(),
            onSubscriptionFault: raised => fault = raised.Exception);
        var kernel = await server.InstallAsync(LocalTerminalIdentity.WithCallbackSubscriptionId(
            package,
            LocalTerminalIdentity.CreateCallbackSubscriptionId()));
        server.Subscriptions.On<ChainAggroEvent>().UseProjecting(kernel, "sub", (_, payload, _) =>
        {
            pushed = payload.ToArray();
            return ValueTask.CompletedTask;
        });

        server.Subscriptions.Publish(new ChainAggroEvent("monster", 4));
        for (var i = 0; pushed is null && fault is null && i < 500; i++)
        {
            await Task.Delay(10);
        }

        Assert.Null(fault);
        Assert.NotNull(pushed);
        return assembly.GetTypes()
            .Single(static type => type.Name.EndsWith("PluginPackage", StringComparison.Ordinal))
            .GetMethod("ReadProjectedPayload")!
            .Invoke(null, [new ReadOnlyMemory<byte>(pushed)])!;
    }

    private static BindingDescriptor Tags()
        => Read("host.probe.getTags", "probe.read.tags", SandboxType.List(SandboxType.String), static _ =>
            SandboxValue.FromList(
                [SandboxValue.FromString("alpha"), SandboxValue.FromString("beta"), SandboxValue.FromString("gamma")]));

    private static BindingDescriptor Value()
        => Read("host.probe.getValue", "probe.read.value", SandboxType.I32, static id =>
            SandboxValue.FromInt32(id switch { "alpha" => 1, "beta" => 2, _ => 3 }));

    private static BindingDescriptor Read(
        string id,
        string capability,
        SandboxType returns,
        Func<string, SandboxValue> read)
        => new(
            id,
            SemVersion.One,
            [SandboxType.String],
            returns,
            SandboxEffect.Cpu | SandboxEffect.HostStateRead |
            (returns == SandboxType.I32 ? SandboxEffect.None : SandboxEffect.Alloc),
            capability,
            BindingCostModel.Fixed(1),
            AuditLevel.PerResource,
            BindingSafety.ReadOnlyExternal,
            (context, args, _) =>
            {
                var startedAt = DateTimeOffset.UtcNow;
                context.Audit.Write(new SandboxAuditEvent(
                    context.RunId,
                    "BindingCall",
                    startedAt,
                    true,
                    BindingId: id,
                    CapabilityId: capability,
                    Effect: SandboxEffect.HostStateRead,
                    ResourceId: "tag",
                    Fields: context.BindingAuditFields("probe", startedAt)));
                return ValueTask.FromResult(read(((StringValue)args[0]).Value));
            },
            CompiledBinding.RuntimeStub("DotBoxD.Kernels.Runtime.CompiledRuntime", "CallBinding"),
            GrantValidator: static (_, _) => { });

    private sealed record Expected(string Id, string Kept, int Total);
}
