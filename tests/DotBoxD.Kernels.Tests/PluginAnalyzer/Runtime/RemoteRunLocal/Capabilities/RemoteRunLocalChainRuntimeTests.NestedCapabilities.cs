using DotBoxD.Kernels.Model;
using DotBoxD.Kernels.Tests.PluginAnalyzer.Core;
using DotBoxD.Plugins;
using DotBoxD.Plugins.Runtime;

namespace DotBoxD.Kernels.Tests.PluginAnalyzer.Runtime;

public sealed record GuardedStats(int Level, [property: Capability("event.read.secret")] int Secret);

public sealed record GuardedMonster(
    string Name,
    [property: Capability("event.read.health")] int Health,
    GuardedStats Stats);

public abstract record GuardedBeing
{
    [Capability("event.read.age")]
    public virtual int Age { get; init; }
}

public sealed record GuardedElf : GuardedBeing
{
    public override int Age { get; init; }
}

[PolymorphicHandle(nameof(Id))]
public record GuardedEntity(long Id, [property: Capability("event.read.armor")] int Armor);

public sealed record GuardedShapesEvent(
    string Zone,
    GuardedElf Elf,
    GuardedEntity Leader,
    List<GuardedEntity> Enemies,
    Dictionary<string, GuardedStats> ByName);

[Hook("guarded.nested", typeof(GuardedNestedResult))]
public sealed record GuardedNestedEvent(string Zone, GuardedMonster Monster, List<GuardedMonster> Pack);

public readonly record struct GuardedNestedResult(bool Success, string? Reason) : IHookResult;

/// <summary>
/// The generator and the host check nested <c>[Capability]</c> members separately. Each chain here must declare the
/// capabilities listed, and a host that sees that package must accept it with them and reject it without them.
/// </summary>
public sealed partial class RemoteRunLocalChainRuntimeTests
{
    private const string Health = "event.read.health";
    private const string Secret = "event.read.secret";

    [Theory]
    [InlineData(".Select(e => e.Zone).RunLocal((v, ctx) => { })")]
    [InlineData(".Select(e => e.Monster.Name).RunLocal((v, ctx) => { })")]
    [InlineData(".Where(e => e.Monster.Stats.Level > 1).Select(e => e.Zone).RunLocal((v, ctx) => { })")]
    [InlineData(".Select(e => e.Pack.Count).RunLocal((v, ctx) => { })")]
    [InlineData(".Select(e => { return e.Monster.Name; }).RunLocal((v, ctx) => { })")]
    [InlineData(".Select(e => { return e.Pack.Count; }).RunLocal((v, ctx) => { })")]
    [InlineData(".Where(e => e.Monster.Health > 1).Select(e => e.Zone).RunLocal((v, ctx) => { })", Health)]
    [InlineData(".Select(e => (e.Monster).Health).RunLocal((v, ctx) => { })", Health)]
    [InlineData(".Select(e => e.Monster.Stats.Secret).RunLocal((v, ctx) => { })", Secret)]
    [InlineData(".Select(e => e.Monster.Stats).RunLocal((v, ctx) => { })", Secret)]
    [InlineData(".Select(e => { return e.Monster.Health; }).RunLocal((v, ctx) => { })", Health)]
    [InlineData(".Select(e => e.Monster).RunLocal((v, ctx) => { })", Health, Secret)]
    [InlineData(".Select(e => e.Monster).Select(m => m.Name).RunLocal((v, ctx) => { })", Health, Secret)]
    [InlineData(".Select(e => new { e.Monster, e.Zone }).Select(p => p.Zone).RunLocal((v, ctx) => { })", Health, Secret)]
    [InlineData(".Select(e => { var m = e.Monster; return m.Health; }).RunLocal((v, ctx) => { })", Health, Secret)]
    [InlineData(".Select(e => { var x = e; return x.Zone; }).RunLocal((v, ctx) => { })", Health, Secret)]
    [InlineData(".Select(e => { var n = 0; foreach (var m in e.Pack) { n += m.Health; } return n; }).RunLocal((v, ctx) => { })", Health, Secret)]
    [InlineData(".Where(e => IsHere(e)).Select(e => e.Zone).RunLocal((v, ctx) => { })", Health, Secret)]
    [InlineData(".RunLocal((v, ctx) => { })", Health, Secret)]
    [InlineData(".Where(e => e.Zone == \"z\").RegisterLocal((e, ctx) => new Ev.GuardedNestedResult { Success = true })", Health, Secret)]
    public async Task Generated_chain_declares_the_nested_capabilities_the_host_requires(
        string chain,
        params string[] expected)
    {
        var package = LowerGuardedChain(chain);

        Assert.Equal(expected, EventReads(package));
        await ShouldHandleGuarded(package);

        if (expected.Length > 0)
        {
            var exception = await Assert.ThrowsAsync<SandboxValidationException>(
                () => ShouldHandleGuarded(WithoutEventReads(package)));
            Assert.All(expected, id => Assert.Contains(
                exception.Diagnostics,
                diagnostic => diagnostic.Code == "DBXK044" && diagnostic.Message.Contains(id, StringComparison.Ordinal)));
        }
    }

    [Theory]
    [InlineData(".Select(e => e.Zone).RunLocal((v, ctx) => { })")]
    [InlineData(".Select(e => e.Elf.Age).RunLocal((v, ctx) => { })", "event.read.age")]
    [InlineData(".Select(e => e.Elf).RunLocal((v, ctx) => { })", "event.read.age")]
    [InlineData(".Select(e => e.Enemies).RunLocal((v, ctx) => { })", "event.read.armor")]
    [InlineData(".Select(e => e.ByName).RunLocal((v, ctx) => { })", Secret)]
    public async Task Generator_and_host_agree_on_inherited_members_handles_and_maps(string select, params string[] expected)
    {
        var package = LowerToPackage(HostPrelude + $$"""

            public static class GuardedShapesUsage
            {
                public static void Configure(RemoteHookRegistry hooks)
                    => hooks.On<Ev.GuardedShapesEvent>(){{select}};
            }
            """);

        Assert.Equal(expected, EventReads(package));
        await ShouldHandleGuardedShapes(package);
        if (expected.Length > 0)
        {
            await Assert.ThrowsAsync<SandboxValidationException>(() => ShouldHandleGuardedShapes(WithoutEventReads(package)));
        }
    }

    [Fact]
    public void Generated_chain_that_tests_a_handle_does_not_declare_its_members()
    {
        var package = LowerToPackage(HostPrelude + """

            [PolymorphicHandle(nameof(Id))]
            [HandleSubtype(typeof(Knight), "knight", "being.knight", "being.knight.read")]
            public abstract record Being(long Id, [property: Capability("event.read.armor")] int Armor);

            public sealed record Knight(long Id, int Armor) : Being(Id, Armor);

            public sealed record BeingEvent(string Zone, Being Leader);

            public static class HandleUsage
            {
                public static void Configure(RemoteHookRegistry hooks)
                    => hooks.On<BeingEvent>().Where(e => e.Leader is Knight).Select(e => e.Zone).RunLocal((v, ctx) => { });
            }
            """);

        Assert.Contains("being.knight.read", package.Manifest.RequiredCapabilities);
        Assert.Empty(EventReads(package));
    }

    [Theory]
    [InlineData("e.Zone", "e.Monster.Name == \"orc\"")]
    [InlineData("e.Zone", "e.Monster.Health > 1", Health)]
    [InlineData("$\"{e.Monster.Stats.Secret}\"", "true", Secret)]
    public async Task Generated_event_kernel_declares_the_nested_capabilities_the_host_requires(
        string message,
        string shouldHandle,
        params string[] expected)
    {
        var package = PluginAnalyzerGeneratedPackageFactory.Create(
            $$"""
            using DotBoxD.Plugins;
            using DotBoxD.Plugins.Runtime;
            using DotBoxD.Abstractions;
            using Ev = global::DotBoxD.Kernels.Tests.PluginAnalyzer.Runtime;

            namespace Sample;

            [Plugin("guarded-kernel")]
            public sealed partial class GuardedKernel : IEventKernel<Ev.GuardedNestedEvent>
            {
                public bool ShouldHandle(Ev.GuardedNestedEvent e, HookContext ctx) => {{shouldHandle}};

                public void Handle(Ev.GuardedNestedEvent e, HookContext ctx)
                    => ctx.Messages.Send(e.Zone, {{message}});
            }
            """,
            "Sample.GuardedPluginPackage",
            typeof(GuardedNestedEvent));

        Assert.Equal(expected, EventReads(package));
        await ShouldHandleGuarded(package);
    }

    // The generator does not follow list indexes or inlined arguments, so it declares everything the value holds.
    [Theory]
    [InlineData(".Select(e => { return e.Pack[0].Name; }).RunLocal((v, ctx) => { })")]
    [InlineData(".Where(e => IsHurt(e.Monster)).Select(e => e.Zone).RunLocal((v, ctx) => { })")]
    public async Task Generated_chain_may_declare_more_than_the_host_requires(string chain)
    {
        var package = LowerGuardedChain(chain);

        Assert.Equal([Health, Secret], EventReads(package));
        await ShouldHandleGuarded(package);
    }

    [Fact]
    public void Ignored_member_that_nests_ever_larger_types_is_reported_without_a_stack_overflow()
        => Assert.Contains(
            ChainGeneratorDiagnostics(HostPrelude + """

                public sealed class Loop<T>
                {
                    public int Value { get; set; }
                    public Loop<Loop<T>> Next { get; set; }
                }

                public sealed class Holder
                {
                    public string Name { get; set; }
                    [System.Text.Json.Serialization.JsonIgnore] public Loop<int> Loop { get; set; }
                }

                public sealed record LoopEvent(string Zone, Holder Holder);

                public static class LoopUsage
                {
                    public static void Configure(RemoteHookRegistry hooks)
                        => hooks.On<LoopEvent>().Select(e => { var l = e.Holder.Loop; return l.Value; }).RunLocal((v, ctx) => { });
                }
                """),
            d => string.Equals(d.Id, "DBXK111", StringComparison.Ordinal));

    private static PluginPackage LowerGuardedChain(string chain)
        => LowerToPackage(HostPrelude + $$"""

            public static class NestedCapabilityUsage
            {
                public static void Configure(RemoteHookRegistry hooks)
                    => hooks.On<Ev.GuardedNestedEvent>(){{chain}};

                [KernelMethod]
                public static bool IsHurt(Ev.GuardedMonster monster) => monster.Health < 5;

                [KernelMethod]
                public static bool IsHere(Ev.GuardedNestedEvent e) => e.Zone == "z";
            }
            """);

    private static IEnumerable<string> EventReads(PluginPackage package)
        => package.Manifest.RequiredCapabilities.Where(static id => id.StartsWith("event.", StringComparison.Ordinal));

    private static async Task ShouldHandleGuarded(PluginPackage package)
    {
        using var server = PluginServer.Create(new InMemoryPluginMessageSink(), defaultPolicy: ChainPolicyWithEventRead());
        var kernel = await server.InstallAsync(package);
        var monster = new GuardedMonster("orc", 3, new GuardedStats(2, 7));
        await kernel.ShouldHandleAsync(
            ConventionEventAdapter<GuardedNestedEvent>.Create(),
            new GuardedNestedEvent("z", monster, [monster]));
    }

    private static async Task ShouldHandleGuardedShapes(PluginPackage package)
    {
        using var server = PluginServer.Create(new InMemoryPluginMessageSink(), defaultPolicy: ChainPolicyWithEventRead());
        var kernel = await server.InstallAsync(package);
        var entity = new GuardedEntity(7, 3);
        await kernel.ShouldHandleAsync(
            ConventionEventAdapter<GuardedShapesEvent>.Create(),
            new GuardedShapesEvent("z", new GuardedElf { Age = 90 }, entity, [entity], new() { ["a"] = new(2, 7) }));
    }

    // What a hand-edited package looks like: same verified IR, but it no longer admits to the reads.
    private static PluginPackage WithoutEventReads(PluginPackage package)
    {
        var metadata = new Dictionary<string, string>(package.Module.Metadata, StringComparer.Ordinal);
        metadata.Remove("requiredCapabilities");
        return package with
        {
            Manifest = package.Manifest with
            {
                RequiredCapabilities = package.Manifest.RequiredCapabilities
                    .Where(static id => !id.StartsWith("event.", StringComparison.Ordinal))
                    .ToArray()
            },
            Module = package.Module with { Metadata = metadata }
        };
    }
}
