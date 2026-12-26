using System.Reflection;
using DotBoxD.Kernels.Bindings;
using DotBoxD.Kernels.Model;
using DotBoxD.Kernels.Policies;
using DotBoxD.Kernels.Runtime;
using DotBoxD.Kernels.Sandbox;

namespace DotBoxD.Kernels.Tests.PluginAnalyzer.HostBinding;

/// <summary>
/// The kernel chooses the string a host-service audit names as its resource, so that string must not be able to
/// forge audit lines, leak a secret, or flood the audit trail.
/// </summary>
public sealed class HostServiceAuditResourceIdTests
{
    private const string BindingId = "probe.resource.read";

    [Theory]
    [InlineData("npc-1")]
    [InlineData("zone:npc.7")]
    [InlineData("Café 東京")]
    [InlineData("a@b")]
    [InlineData("")]
    public async Task Ordinary_ids_are_recorded_unchanged(string id)
        => Assert.Equal($"entity:{id}", await RecordedResourceIdAsync(id));

    [Theory]
    [InlineData("npc-1\nBindingCall success=true entity:forged")]
    [InlineData("npc-1\u001b[2K")]
    [InlineData("token=abc123")]
    [InlineData("Authorization: Bearer abc123")]
    [InlineData("https://user:hunter2@example.test/npc")]
    [InlineData("//user:hunter2@example.test/npc")]
    public async Task Unsafe_ids_are_redacted(string id)
    {
        var resourceId = await RecordedResourceIdAsync(id);

        Assert.Equal("entity:[redacted]", resourceId);
        Assert.Equal(resourceId, AuditTextSanitizer.SanitizeAndRedact(resourceId!));
    }

    [Fact]
    public async Task Only_ids_over_the_opaque_id_limit_are_redacted_for_length()
    {
        var longest = new string('a', 256);

        Assert.Equal($"entity:{longest}", await RecordedResourceIdAsync(longest));
        Assert.Equal("entity:[redacted]", await RecordedResourceIdAsync(longest + "a"));
    }

    private static async Task<string?> RecordedResourceIdAsync(string id)
    {
        var method = typeof(IResourceWorld).GetMethod(nameof(IResourceWorld.Read))!;
        var descriptor = HostServiceBindingFactory.CreateBinding(
            method, method, new ResourceWorld(), capability: null, method.GetCustomAttribute<HostBindingAttribute>());
        var audit = new InMemoryAuditSink();
        var limits = new ResourceLimits(
            MaxFuel: 10_000,
            MaxAllocatedBytes: 1_000_000,
            MaxHostCalls: 10,
            MaxWallTime: TimeSpan.FromSeconds(30));
        using var context = new SandboxContext(
            SandboxRunId.New(),
            SandboxPolicyBuilder.Create().Build() with { ResourceLimits = limits },
            new ResourceMeter(limits),
            new BindingRegistryBuilder().Add(descriptor).Build(),
            audit,
            CancellationToken.None,
            moduleHash: "module-hash",
            policyHash: "policy-hash");

        Assert.Equal(
            SandboxValue.FromInt32(id.Length),
            await descriptor.Invoke(context, [SandboxValue.FromString(id)], CancellationToken.None));
        return Assert.Single(audit.Events).ResourceId;
    }

    public interface IResourceWorld
    {
        [HostBinding(BindingId, "probe.resource.read", SandboxEffect.Cpu | SandboxEffect.HostStateRead)]
        int Read(string id);
    }

    private sealed class ResourceWorld : IResourceWorld
    {
        public int Read(string id) => id.Length;
    }
}
