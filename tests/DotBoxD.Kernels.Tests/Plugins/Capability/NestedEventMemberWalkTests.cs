using System.Reflection;
using DotBoxD.Kernels.Model;
using DotBoxD.Kernels.Sandbox;
using DotBoxD.Plugins.Runtime;
using DotBoxD.Plugins.Runtime.Input;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace DotBoxD.Kernels.Tests.Plugins;

/// <summary>Which gated members the host finds below an event property.</summary>
public sealed class NestedEventMemberWalkTests
{
    private const string Health = "event.read.creature.health";
    private static readonly SandboxType NameAndHealth = SandboxType.Record([SandboxType.String, SandboxType.I32]);

    [Fact]
    public void Gate_two_records_down_is_found()
        => AssertHealthIsGated<OuterEvent>("e_Outer");

    [Fact]
    public void Gate_below_a_public_field_is_found()
        => AssertHealthIsGated<FieldEvent>("e_Holder");

    [Fact]
    public void Ungated_event_with_an_ignored_member_of_a_missing_assembly_has_no_gate()
        => Assert.Empty(GatedParametersOfMobEvent(
            """
            public string Name { get; set; }
            public int Health { get; set; }
            [System.Text.Json.Serialization.JsonIgnore] public Mesh Model { get; set; }
            """));

    [Fact]
    public void Ungated_event_with_members_of_a_missing_assembly_has_no_gate()
        => Assert.Empty(GatedParametersOfMobEvent("public Mesh Model { get; set; } public Mesh Shadow;"));

    [Fact]
    public void Gates_beside_and_on_a_member_of_a_missing_assembly_are_found()
    {
        var gated = Assert.Single(GatedParametersOfMobEvent(
            """
            [DotBoxD.Abstractions.Capability("event.read.model")] public Mesh Model { get; set; }
            [DotBoxD.Abstractions.Capability("event.read.creature.health")] public int Health { get; set; }
            """)).Value;

        Assert.False(gated.HasMemberIndexes);
        Assert.Equal([Health, "event.read.model"], gated.Capabilities.Order(StringComparer.Ordinal));
    }

    [Fact]
    public void Ignored_member_is_not_inspected_for_a_marshalled_shape()
        => Assert.Empty(GatedParametersOfMobEvent(
            """
            public string Name { get; set; }
            public int Health { get; set; }
            [System.Text.Json.Serialization.JsonIgnore] public Model Model { get; set; }
            """,
            "public class Model { [Note, DotBoxD.Abstractions.Capability(\"x\")] public int Size { get; set; } }"));

    [Fact]
    public void Attribute_of_a_missing_assembly_is_harmless_where_no_gate_can_be_declared()
        => Assert.Empty(GatedParametersOfMobEvent("[Note] public int Health { get; set; }"));

    [Theory]
    [InlineData("[Note, DotBoxD.Abstractions.Capability(\"x\")] public int Health { get; set; }", "'Mob.Health'")]
    [InlineData("[DotBoxD.Abstractions.Capability(\"x\")] public new int Skin { get; set; }", "'Mob'")]
    public void Gate_that_a_missing_assembly_hides_is_rejected(string member, string source)
    {
        var exception = Assert.Throws<SandboxValidationException>(() => GatedParametersOfMobEvent(
            member,
            "public class MobBase { public Mesh Skin { get; set; } }",
            "MobBase"));

        var diagnostic = Assert.Single(exception.Diagnostics);
        Assert.Equal("DBXK044", diagnostic.Code);
        Assert.Contains(source, diagnostic.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Assembly_named_like_the_framework_is_still_checked()
    {
        var gated = Assert.Single(GatedParametersOfMobEvent(
            "[DotBoxD.Abstractions.Capability(\"event.read.creature.health\")] public int Health { get; set; }",
            assembly: "System.Game")).Value;

        Assert.Equal([Health], gated.Capabilities);
    }

    [Fact]
    public void Reshaped_class_is_gated_by_the_interface_it_implements()
        => Assert.Equal([Health], GatedParameters<GoblinEvent>("e_Goblin")["e_Goblin"].Capabilities);

    [Fact]
    public void Event_interface_property_that_is_redeclared_drops_the_gates_of_the_hidden_one()
    {
        Assert.Equal([Health], GatedParameters<IInheritingEvent>("e_Subject")["e_Subject"].Capabilities);
        Assert.Empty(GatedParameters<IRedeclaringEvent>("e_Subject"));
    }

    [Fact]
    public void Event_interface_property_keeps_its_gate_beside_another_of_the_same_name()
    {
        Assert.Equal(["event.read.other"], GatedParameters<IRegatingEvent>("e_Subject")["e_Subject"].Capabilities);
        Assert.Equal([Health], GatedParameters<ISiblingsEvent>("e_Subject")["e_Subject"].Capabilities);
    }

    private static IReadOnlyDictionary<string, GatedEventParameter> GatedParameters<TEvent>(string parameter)
        => PluginEventMemberCapabilities.GatedParameters(typeof(TEvent), [new Parameter(parameter, NameAndHealth)]);

    private static void AssertHealthIsGated<TEvent>(string parameter)
    {
        var gated = PluginEventMemberCapabilities.GatedParameters(
            typeof(TEvent),
            ConventionEventAdapter<TEvent>.Create().Parameters);

        Assert.True(gated[parameter].HasMemberIndexes);
        Assert.Equal([Health], gated[parameter].Capabilities);
    }

    private static IReadOnlyDictionary<string, GatedEventParameter> GatedParametersOfMobEvent(
        string mobMembers,
        string otherTypes = "",
        string mobBase = "object",
        string assembly = "Mobs")
    {
        var suffix = Guid.NewGuid().ToString("N");
        // Only the second assembly is loaded, as on a host that does not deploy an optional dependency.
        var engine = Compile("OptionalEngine" + suffix, "public class Mesh { } public class NoteAttribute : System.Attribute { }");
        var mobs = Compile(
            assembly + suffix,
            $$"""
            public class Mob : {{mobBase}} { {{mobMembers}} }
            public class MobEvent { public Mob Mob { get; set; } }
            {{otherTypes}}
            """,
            MetadataReference.CreateFromImage(engine));
        var eventType = Assembly.Load(mobs).GetType("MobEvent", throwOnError: true)!;
        return PluginEventMemberCapabilities.GatedParameters(eventType, [new Parameter("e_Mob", NameAndHealth)]);
    }

    private static byte[] Compile(string name, string source, params MetadataReference[] references)
    {
        var platform = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!)
            .Split(Path.PathSeparator)
            .Append(typeof(CapabilityAttribute).Assembly.Location)
            .Distinct(StringComparer.Ordinal)
            .Select(static path => MetadataReference.CreateFromFile(path));
        using var image = new MemoryStream();
        var result = CSharpCompilation.Create(
            name,
            [CSharpSyntaxTree.ParseText(source)],
            [.. platform, .. references],
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary)).Emit(image);
        Assert.True(result.Success, string.Join(Environment.NewLine, result.Diagnostics));
        return image.ToArray();
    }

    private sealed record Creature(string Name, [property: Capability(NestedEventMemberWalkTests.Health)] int Health);

    private sealed record Outer(Creature Inner);

    private sealed record OuterEvent(Outer Outer);

    private sealed class Holder
    {
        public Creature Held = new("", 0);
    }

    private sealed record FieldEvent(Holder Holder);

    private interface ILiving
    {
        [Capability(NestedEventMemberWalkTests.Health)]
        int Health { get; }
    }

    private sealed record Goblin(int Health) : ILiving;

    private sealed record GoblinEvent(Goblin Goblin);

    private sealed record Open(string Name, int Level);

    private interface IBaseEvent
    {
        Creature Subject { get; }
    }

    private interface IInheritingEvent : IBaseEvent;

    private interface IRedeclaringEvent : IBaseEvent
    {
        new Open Subject { get; }
    }

    private sealed record Regated(string Name, [property: Capability("event.read.other")] int Health);

    private interface IRegatingEvent : IBaseEvent
    {
        new Regated Subject { get; }
    }

    private interface IOpenEvent
    {
        Open Subject { get; }
    }

    private interface ISiblingsEvent : IOpenEvent, IBaseEvent;
}
