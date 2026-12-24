using System.Reflection;
using DotBoxD.Kernels.Policies;
using DotBoxD.Kernels.Sandbox;
using DotBoxD.Kernels.Sandbox.Values;
using DotBoxD.Plugins;
using DotBoxD.Plugins.Runtime.Rpc;

namespace DotBoxD.Kernels.Tests.PluginAnalyzer.Runtime;

/// <summary>
/// A <c>Select</c> with a statement body: loops, branches, locals and host calls run on the server for each event,
/// and only the value it returns crosses to the native <c>RunLocal</c>.
/// </summary>
public sealed partial class RemoteRunLocalChainRuntimeTests
{
    private const string TagWorld = """

        public interface ITagWorld
        {
            [HostBinding("host.probe.getTags", "probe.read.tags", SandboxEffect.Cpu | SandboxEffect.HostStateRead)]
            System.Collections.Generic.IReadOnlyList<string> GetTags(string id);

            [HostBinding("host.probe.getValue", "probe.read.value", SandboxEffect.Cpu | SandboxEffect.HostStateRead)]
            int GetValue(string id);
        }

        """;

    private const string LoopingSelectSource = HostPrelude + TagWorld + """
        public sealed record Enriched(string Zone, System.Collections.Generic.List<string> Kept, int Total);

        public static class LoopingSelectUsage
        {
            public static void Configure(RemoteHookRegistry hooks)
                => hooks.On<Ev.EncounterEvent>().Where(e => e.Distance <= 4)
                    .Select((e, ctx) =>
                    {
                        var world = 0;
                        var kept = new System.Collections.Generic.List<string>();
                        foreach (var tag in ctx.Host<ITagWorld>().GetTags(e.Zone))
                        {
                            if (tag == "beta")
                            {
                                continue;
                            }

                            world += ctx.Host<ITagWorld>().GetValue(tag);
                            kept.Add(tag);
                        }

                        return new Enriched(e.Zone, kept, world);
                    })
                    .RunLocal((enriched, ctx) => { });
        }
        """;

    // Both Selects use the same local names for different types, and one local is named like the parameter the
    // generated kernel uses for the event's Zone.
    private const string TwoLoopingSelectsSource = HostPrelude + TagWorld + """
        public static class TwoLoopingSelectsUsage
        {
            public static void Configure(RemoteHookRegistry hooks)
                => hooks.On<Ev.EncounterEvent>()
                    .Select((e, ctx) =>
                    {
                        var e_Zone = 0;
                        var items = new System.Collections.Generic.List<int>();
                        foreach (var item in e.MonsterIds)
                        {
                            e_Zone += item;
                            items.Add(item + e.Distance);
                        }

                        items.Add(e_Zone);
                        if (e.Zone == "crypt")
                        {
                            items.Add(5);
                        }

                        return items;
                    })
                    .Select(numbers =>
                    {
                        var items = 0L;
                        foreach (var item in numbers)
                        {
                            items += item;
                        }

                        return items;
                    })
                    .Where(total => total < 100)
                    .RunLocal((total, ctx) => { });
        }
        """;

    private const string WholeEventSelectSource = HostPrelude + """
        public sealed record Wrapped(Ev.EncounterEvent Event, int Monsters);

        public static class WholeEventSelectUsage
        {
            public static void Configure(RemoteHookRegistry hooks)
                => hooks.On<Ev.EncounterEvent>().Where(e => e.Distance <= 4)
                    .Select(e =>
                    {
                        var count = 0;
                        foreach (var id in e.MonsterIds)
                        {
                            count++;
                        }

                        return new Wrapped(e, count);
                    })
                    .RunLocal((wrapped, ctx) => { });
        }
        """;

    [Fact]
    public async Task A_select_can_loop_over_host_reads_and_return_one_record()
    {
        var payload = await PushFirstMatchingHosted(LoopingSelectSource, Matching, Filtered);

        var enriched = Assert.IsType<RecordValue>(DecodeValue(LoopingSelectSource, payload));
        Assert.Equal("crypt", ((StringValue)enriched.Fields[0]).Value);
        Assert.Equal(
            ["alpha", "gamma"],
            ((ListValue)enriched.Fields[1]).Values.Select(static tag => ((StringValue)tag).Value));
        Assert.Equal(84, ((I32Value)enriched.Fields[2]).Value);
    }

    [Fact]
    public void A_select_with_statements_asks_only_for_what_it_reads()
    {
        var package = LowerToPackage(LoopingSelectSource);

        Assert.Equal(["probe.read.tags", "probe.read.value"], package.Manifest.RequiredCapabilities.Order());
        Assert.Equal("global::ChainSample.Enriched", Assert.Single(package.Manifest.Subscriptions).ProjectedType);
    }

    [Fact]
    public async Task Two_selects_with_the_same_local_names_do_not_share_them()
    {
        // 3+1+4+1+5 = 14; each id plus the distance 3 sums to 29; 29 + 14 + 5 for "crypt" = 48.
        var payload = await PushFirstMatchingHosted(
            TwoLoopingSelectsSource,
            Matching,
            Matching with { MonsterIds = [200] });

        Assert.Equal(48L, DecodeReflective<long>(payload));
        Assert.Equal(48L, DecodeGenerated<long>(TwoLoopingSelectsSource, payload));
    }

    [Fact]
    public async Task A_select_with_statements_can_pass_the_whole_event_on()
    {
        var payload = await PushFirstMatchingHosted(WholeEventSelectSource, Matching, Filtered);

        var wrapped = Assert.IsType<RecordValue>(DecodeValue(WholeEventSelectSource, payload));
        Assert.Equal(9, ((RecordValue)wrapped.Fields[0]).Fields.Count);
        Assert.Equal(5, ((I32Value)wrapped.Fields[1]).Value);
    }

    [Theory]
    [InlineData("(e, ctx) => ctx.Host<IAsyncTags>().GetValueAsync(e.Zone)")]
    [InlineData("(e, ctx) => { return ctx.Host<IAsyncTags>().GetValueAsync(e.Zone); }")]
    [InlineData("async (e, ctx) => { return await ctx.Host<IAsyncTags>().GetValueAsync(e.Zone); }")]
    public async Task Returning_a_call_hands_on_its_result(string select)
    {
        var source = HostPrelude + $$"""

            public interface IAsyncTags
            {
                [HostBinding("host.probe.getValue", "probe.read.value", SandboxEffect.Cpu | SandboxEffect.HostStateRead)]
                System.Threading.Tasks.ValueTask<int> GetValueAsync(string id);
            }

            public static class DirectReturnUsage
            {
                public static void Configure(RemoteHookRegistry hooks)
                    => hooks.On<Ev.EncounterEvent>().Where(e => e.Distance <= 4)
                        .Select({{select}})
                        .RunLocal((value, ctx) => { });
            }
            """;

        var payload = await PushFirstMatchingHosted(source, Matching, Filtered);

        Assert.Equal(42, DecodeReflective<int>(payload));
    }

    [Theory]
    [InlineData("return nameof(e.Health);", false)]
    [InlineData("return nameof(e) + e.Zone;", false)]
    [InlineData("var health = e.Health; return e.Zone;", true)]
    public void Naming_a_property_does_not_read_it(string body, bool reads)
    {
        var package = LowerToPackage(HostPrelude + $$"""

            public sealed record GuardedEvent([property: Capability("event.read.health")] int Health, string Zone);

            public static class GuardedSelectUsage
            {
                public static void Configure(RemoteHookRegistry hooks)
                    => hooks.On<GuardedEvent>().Select(e => { {{body}} }).RunLocal((value, ctx) => { });
            }
            """);

        Assert.Equal(reads, package.Manifest.RequiredCapabilities.Contains("event.read.health"));
    }

    [Fact]
    public async Task The_generated_step_composes_like_the_generated_chain()
    {
        // Delete the generator and hand-write it: the step is public IR, and the public composer merges it.
        var assembly = Compile(LoopingSelectSource, enableInterceptors: true);
        var step = assembly.GetTypes()
            .Where(static type => type.Name.StartsWith("HookChainStageStep_", StringComparison.Ordinal))
            .Select(static type => (LoweredPipelineStep)type
                .GetMethod("Create", BindingFlags.Public | BindingFlags.Static)!.Invoke(null, null)!)
            .Single(static candidate => candidate.Kind == LoweredPipelineStepKind.Projection);
        Assert.NotEmpty(step.Prefix);

        var result = SandboxType.Record([SandboxType.String, SandboxType.List(SandboxType.String), SandboxType.I32]);
        var module = LoweredPipelineComposer.Compose(new LoweredPipelineComposition("composed", [step], result));
        using var host = SandboxHost.Create(static builder =>
        {
            builder.AddDefaultPureBindings();
            AddChainHostBindings(builder);
            builder.UseInterpreter();
        });
        var plan = await host.PrepareAsync(module, SandboxPolicyBuilder.Create()
            .Grant("probe.read.*", new { }, SandboxEffect.HostStateRead)
            .WithFuel(100_000)
            .Build());
        var composed = await host.ExecuteAsync(plan, "Handle", KernelRpcMarshaller.ToSandboxValue(Matching, typeof(EncounterEvent)));

        Assert.True(composed.Succeeded, composed.Error?.SafeMessage);
        var generated = await PushFirstMatchingHosted(LoopingSelectSource, Matching, Filtered);
        Assert.Equal(DecodeValue(LoopingSelectSource, generated), composed.Value);
    }

    private static SandboxValue DecodeValue(string source, byte[] payload)
    {
        var package = LowerToPackage(source);
        var handle = package.Module.Functions.Single(function => function.Id == package.Entrypoints.Handle);
        return KernelRpcValueConverter.ToSandboxValue(KernelRpcBinaryCodec.DecodeValue(payload), handle.ReturnType);
    }
}
