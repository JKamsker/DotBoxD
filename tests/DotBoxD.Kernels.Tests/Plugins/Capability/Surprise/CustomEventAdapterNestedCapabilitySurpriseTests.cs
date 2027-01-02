using DotBoxD.Kernels.Model;
using DotBoxD.Kernels.Sandbox;
using DotBoxD.Plugins;
using static DotBoxD.Kernels.Tests.Plugins.NestedEventPackage;

namespace DotBoxD.Kernels.Tests.Plugins;

public sealed class CustomEventAdapterNestedCapabilitySurpriseTests
{
    private const string Health = "event.read.creature.health";

    [Fact]
    public async Task Scalar_adapter_projection_of_a_gated_member_requires_its_capability()
    {
        var adapter = new ScalarCreatureAdapter();
        using var server = PluginServer.Create();
        var kernel = await server.InstallAsync(Create(
            adapter.EventName,
            adapter.Parameters,
            [Return(IsPositive(Var("e_Creature")))],
            []));

        var exception = await Assert.ThrowsAsync<SandboxValidationException>(
            () => kernel.ShouldHandleAsync(adapter, new CreatureEvent(new Creature(3))).AsTask());

        var diagnostic = Assert.Single(exception.Diagnostics);
        Assert.Equal("DBXK044", diagnostic.Code);
        Assert.Contains($"(missing: ShouldHandle: {Health}).", diagnostic.Message, StringComparison.Ordinal);
    }

    private sealed record CreatureEvent(Creature Creature);

    private sealed record Creature([property: Capability(Health)] int Health);

    private sealed class ScalarCreatureAdapter : IPluginEventAdapter<CreatureEvent>
    {
        public string EventName => nameof(CreatureEvent);

        public IReadOnlyList<Parameter> Parameters { get; } = [new("e_Creature", SandboxType.I32)];

        public IReadOnlyList<SandboxValue> ToSandboxValues(CreatureEvent e) => [SandboxValue.FromInt32(e.Creature.Health)];
    }
}
