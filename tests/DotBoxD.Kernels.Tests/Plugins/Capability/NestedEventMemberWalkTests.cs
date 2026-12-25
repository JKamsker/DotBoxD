using System.Reflection;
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

    private static void AssertHealthIsGated<TEvent>(string parameter)
    {
        var gated = PluginEventMemberCapabilities.GatedParameters(
            typeof(TEvent),
            ConventionEventAdapter<TEvent>.Create().Parameters);

        Assert.True(gated[parameter].HasMemberIndexes);
        Assert.Equal([Health], gated[parameter].Capabilities);
    }

    private static IReadOnlyDictionary<string, GatedEventParameter> GatedParametersOfMobEvent(string mobMembers)
    {
        var suffix = Guid.NewGuid().ToString("N");
        // Only the second assembly is loaded, as on a host that does not deploy an optional dependency.
        var engine = Compile("OptionalEngine" + suffix, "public class Mesh { }");
        var mobs = Compile(
            "Mobs" + suffix,
            $$"""public class Mob { {{mobMembers}} } public class MobEvent { public Mob Mob { get; set; } }""",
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
}
