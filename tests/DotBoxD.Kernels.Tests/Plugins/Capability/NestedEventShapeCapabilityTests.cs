using System.Collections.Immutable;
using DotBoxD.Kernels.Model;
using DotBoxD.Kernels.Policies;
using DotBoxD.Kernels.Sandbox;
using DotBoxD.Plugins;
using DotBoxD.Plugins.Runtime;
using static DotBoxD.Kernels.Tests.Plugins.NestedEventPackage;

namespace DotBoxD.Kernels.Tests.Plugins;

/// <summary>Gated members on event types and adapters that are not plain records.</summary>
public sealed class NestedEventShapeCapabilityTests
{
    private const string Health = "event.read.creature.health";
    private static readonly SandboxType NameAndHealth = SandboxType.Record([SandboxType.String, SandboxType.I32]);

    [Fact]
    public async Task Overriding_a_gated_member_keeps_its_gate()
        => await AssertHealthMissing(
            ConventionEventAdapter<OverridingEvent>.Create(),
            new OverridingEvent(new Orc { Health = 3 }),
            IsPositive(Get(Var("e_Creature"), 0)));

    [Fact]
    public async Task Inherited_gated_member_keeps_its_gate()
        => await AssertHealthMissing(
            ConventionEventAdapter<InheritingEvent>.Create(),
            new InheritingEvent(new Wolf { Health = 3, Pack = 2 }),
            IsPositive(Get(Var("e_Creature"), 0)));

    [Fact]
    public async Task Own_member_of_an_inheriting_record_stays_open()
        => Assert.True(await RunAsync(
            ConventionEventAdapter<InheritingEvent>.Create(),
            new InheritingEvent(new Wolf { Health = 3, Pack = 2 }),
            [Return(IsPositive(Get(Var("e_Creature"), 1)))]));

    [Theory]
    [InlineData(ExecutionMode.Interpreted)]
    [InlineData(ExecutionMode.Compiled)]
    public async Task Read_in_Handle_is_reported_for_Handle(ExecutionMode mode)
    {
        var adapter = ConventionEventAdapter<InheritingEvent>.Create();
        var exception = await Assert.ThrowsAsync<SandboxValidationException>(() => RunAsync(
            adapter,
            new InheritingEvent(new Wolf { Health = 3, Pack = 2 }),
            [Return(new LiteralExpression(SandboxValue.FromBool(true), Span))],
            [
                new ExpressionStatement(Get(Var("e_Creature"), 0), Span),
                Return(new LiteralExpression(SandboxValue.Unit, Span)),
            ],
            mode));

        Assert.Contains($"(missing: Handle: {Health}).", Assert.Single(exception.Diagnostics).Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Custom_adapter_cannot_hide_a_gated_member_by_moving_it()
        => await AssertHealthMissing(
            new Adapter<InheritingEvent>(
                new Parameter("e_Creature", SandboxType.Record([SandboxType.String, SandboxType.I32, SandboxType.I32])),
                static e => SandboxValue.FromRecord(
                    [SandboxValue.FromString("wolf"), SandboxValue.FromInt32(e.Creature.Pack), SandboxValue.FromInt32(e.Creature.Health)])),
            new InheritingEvent(new Wolf { Health = 3, Pack = 2 }),
            IsPositive(Get(Var("e_Creature"), 2)));

    [Fact]
    public async Task Custom_adapter_over_an_immutable_list_is_gated()
        => await AssertHealthMissing(
            new Adapter<ImmutableListEvent>(
                new Parameter("e_Creatures", SandboxType.List(NameAndHealth)),
                static e => SandboxValue.FromList([.. e.Creatures.Select(static c => Creature("c", c.Health))], NameAndHealth)),
            new ImmutableListEvent([new Wolf { Health = 3 }]),
            IsPositive(Get(Call("list.get", Var("e_Creatures"), Int(0)), 1)));

    [Fact]
    public async Task Custom_adapter_over_a_custom_collection_is_gated()
        => await AssertHealthMissing(
            new Adapter<CustomCollectionEvent>(
                new Parameter("e_Creatures", SandboxType.List(NameAndHealth)),
                static e => SandboxValue.FromList([.. e.Creatures.Select(static c => Creature("c", c.Health))], NameAndHealth)),
            new CustomCollectionEvent([new Wolf { Health = 3 }]),
            IsPositive(Get(Call("list.get", Var("e_Creatures"), Int(0)), 1)));

    [Fact]
    public async Task Custom_adapter_over_an_interface_is_gated()
        => await AssertHealthMissing(
            new Adapter<InterfaceEvent>(
                new Parameter("e_Creature", NameAndHealth),
                static e => Creature("c", e.Creature.Health)),
            new InterfaceEvent(new Troll(3)),
            IsPositive(Get(Var("e_Creature"), 1)));

    [Fact]
    public async Task Custom_adapter_over_a_type_the_marshaller_rejects_still_runs_without_gates()
        => Assert.True(await RunAsync(
            new Adapter<UnmarshallableEvent>(
                new Parameter("e_Region", NameAndHealth),
                static _ => Creature("region", 1)),
            new UnmarshallableEvent(new Region()),
            [Return(IsPositive(Get(Var("e_Region"), 1)))]));

    [Fact]
    public async Task Custom_adapter_over_members_without_a_boxed_getter_runs_without_gates()
        => Assert.True(await RunAsync(
            new Adapter<PacketEvent>(new Parameter("e_Packet", NameAndHealth), static _ => Creature("packet", 1)),
            new PacketEvent(new Packet()),
            [Return(IsPositive(Get(Var("e_Packet"), 1)))]));

    [Fact]
    public async Task Custom_adapter_over_members_without_a_boxed_getter_is_gated()
        => await AssertHealthMissing(
            new Adapter<GatedPacketEvent>(new Parameter("e_Packet", NameAndHealth), static _ => Creature("packet", 1)),
            new GatedPacketEvent(new GatedPacket()),
            IsPositive(Get(Var("e_Packet"), 1)));

    [Fact]
    public async Task Polymorphic_handle_key_needs_no_member_capability()
        => Assert.True(await RunAsync(
            ConventionEventAdapter<HandleEvent>.Create(),
            new HandleEvent(new Handle(7, 3)),
            [Return(new BinaryExpression(Var("e_Creature"), "==", new LiteralExpression(SandboxValue.FromInt64(7), Span), Span))]));

    [Fact]
    public async Task Override_can_replace_the_gate()
    {
        var exception = await Assert.ThrowsAsync<SandboxValidationException>(() => RunAsync(
            ConventionEventAdapter<RegatedEvent>.Create(),
            new RegatedEvent(new Ghost { Health = 3 }),
            [Return(IsPositive(Get(Var("e_Creature"), 0)))]));

        Assert.Contains(
            "(missing: ShouldHandle: event.read.ghost.health).",
            Assert.Single(exception.Diagnostics).Message,
            StringComparison.Ordinal);
    }

    [Fact]
    public async Task Event_interface_keeps_the_gates_of_properties_it_inherits()
    {
        var adapter = new Adapter<IDerivedEvent>(
            new Parameter("e_Creature", SandboxType.Record([SandboxType.I32])),
            static e => SandboxValue.FromRecord([SandboxValue.FromInt32(e.Creature.Health)]));
        await AssertHealthMissing(adapter, new DerivedEvent(new Orc { Health = 3 }), IsPositive(Get(Var("e_Creature"), 0)));

        var top = new Adapter<IDerivedEvent>(
            new Parameter("e_Top", SandboxType.I32),
            static e => SandboxValue.FromInt32(e.Top));
        var exception = await Assert.ThrowsAsync<SandboxValidationException>(
            () => RunAsync(top, new DerivedEvent(new Orc()) { Top = 3 }, [Return(IsPositive(Var("e_Top")))]));
        Assert.Contains($"(missing: Handle: {Health}, ShouldHandle: {Health})", exception.Diagnostics[0].Message, StringComparison.Ordinal);
    }

    private static async Task AssertHealthMissing<TEvent>(
        IPluginEventAdapter<TEvent> adapter,
        TEvent e,
        Expression condition)
    {
        var exception = await Assert.ThrowsAsync<SandboxValidationException>(() => RunAsync(adapter, e, [Return(condition)]));
        var diagnostic = Assert.Single(exception.Diagnostics);
        Assert.Equal("DBXK044", diagnostic.Code);
        Assert.Contains($"(missing: ShouldHandle: {Health}).", diagnostic.Message, StringComparison.Ordinal);
    }

    private static async Task<bool> RunAsync<TEvent>(
        IPluginEventAdapter<TEvent> adapter,
        TEvent e,
        Statement[] shouldHandle,
        Statement[]? handle = null,
        ExecutionMode mode = ExecutionMode.Interpreted)
    {
        using var server = PluginServer.Create(defaultPolicy: SandboxPolicyBuilder.Create()
            .WithFuel(10_000)
            .WithMaxHostCalls(10)
            .WithWallTime(TimeSpan.FromSeconds(10))
            .Build());
        var kernel = await server.InstallAsync(
            Create(adapter.EventName, adapter.Parameters, shouldHandle, [], handle, mode: mode));
        return await kernel.ShouldHandleAsync(adapter, e);
    }

    private static SandboxValue Creature(string name, int health)
        => SandboxValue.FromRecord([SandboxValue.FromString(name), SandboxValue.FromInt32(health)]);

    private abstract class CreatureBase
    {
        [Capability(NestedEventShapeCapabilityTests.Health)]
        public virtual int Health { get; init; }
    }

    private sealed class Orc : CreatureBase
    {
        public override int Health { get; init; }
    }

    private sealed class Wolf : CreatureBase
    {
        public int Pack { get; init; }
    }

    private interface ICreature
    {
        [Capability(NestedEventShapeCapabilityTests.Health)]
        int Health { get; }
    }

    private sealed record Troll(int Health) : ICreature;

    private sealed class Pack : List<Wolf>;

    private class RegionBase
    {
        public string Name { get; init; } = "";
    }

    // Everything here is something the marshaller refuses, or could make a naive type walk run forever.
    private sealed class Region : RegionBase
    {
        public new int Name { get; init; }

        public int[,] Tiles { get; init; } = new int[1, 1];

        public Nested<int>? Growing { get; init; }
    }

    private sealed class Nested<T>
    {
        public T? Value { get; init; }

        public Nested<Nested<T>>? Child { get; init; }
    }

    private class Packet
    {
        private int _position = 1;

        public ref int Position => ref _position;

        public ReadOnlyMemory<byte> Payload { get; init; }
    }

    private sealed class GatedPacket : Packet
    {
        [Capability(NestedEventShapeCapabilityTests.Health)]
        public int Health { get; init; }
    }

    private sealed class Ghost : CreatureBase
    {
        [Capability("event.read.ghost.health")]
        public override int Health { get; init; }
    }

    [PolymorphicHandle(nameof(Id))]
    private sealed record Handle(long Id, [property: Capability(NestedEventShapeCapabilityTests.Health)] int Health);

    private interface IBaseEvent
    {
        Orc Creature { get; }

        [Capability(NestedEventShapeCapabilityTests.Health)]
        int Top { get; }
    }

    private interface IDerivedEvent : IBaseEvent;

    private sealed record DerivedEvent(Orc Creature) : IDerivedEvent
    {
        public int Top { get; init; }
    }

    private sealed record PacketEvent(Packet Packet);

    private sealed record GatedPacketEvent(GatedPacket Packet);

    private sealed record HandleEvent(Handle Creature);

    private sealed record RegatedEvent(Ghost Creature);

    private sealed record OverridingEvent(Orc Creature);

    private sealed record InheritingEvent(Wolf Creature);

    private sealed record ImmutableListEvent(ImmutableList<Wolf> Creatures);

    private sealed record CustomCollectionEvent(Pack Creatures);

    private sealed record InterfaceEvent(ICreature Creature);

    private sealed record UnmarshallableEvent(Region Region);

    private sealed class Adapter<TEvent>(Parameter parameter, Func<TEvent, SandboxValue> value) : IPluginEventAdapter<TEvent>
    {
        public string EventName => typeof(TEvent).Name;

        public IReadOnlyList<Parameter> Parameters { get; } = [parameter];

        public IReadOnlyList<SandboxValue> ToSandboxValues(TEvent e) => [value(e)];
    }
}
