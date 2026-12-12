using DotBoxD.Kernels.Policies;
using DotBoxD.Plugins.Policies;

namespace DotBoxD.Kernels.Tests.Plugins;

public sealed class PluginSessionInstallAndWirePolicyCallbackResultTests
{
    [Fact]
    public async Task Install_and_wire_rejects_null_policy_callback_result_before_wiring_or_ownership()
    {
        using var server = DotBoxD.Plugins.PluginServer.Create(defaultPolicy: LongWallPluginPolicy());
        var session = server.CreateSession();
        var policyCalls = 0;
        var wireCalls = 0;

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(
            async () => await session.InstallAndWireAsync(
                FireDamagePluginPackage.Create(),
                _ => wireCalls++,
                _ =>
                {
                    policyCalls++;
                    return null!;
                }).AsTask());

        Assert.Contains("policy callback", exception.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(1, policyCalls);
        Assert.Equal(0, wireCalls);
        Assert.False(session.Owns("fire-damage"));
        Assert.False(server.Kernels.TryGet("fire-damage", out _));
    }

    [Fact]
    public async Task Install_and_wire_accepts_non_null_policy_callback_result()
    {
        using var server = DotBoxD.Plugins.PluginServer.Create(defaultPolicy: LongWallPluginPolicy());
        var session = server.CreateSession();
        var wireCalls = 0;

        var kernel = await session.InstallAndWireAsync(
            FireDamagePluginPackage.Create(),
            _ => wireCalls++,
            _ => LongWallPluginPolicy());

        Assert.Equal(1, wireCalls);
        Assert.Same(kernel, server.Kernels.Get("fire-damage"));
        Assert.True(session.Owns("fire-damage"));
    }

    private static SandboxPolicy LongWallPluginPolicy()
        => SandboxPolicyBuilder.Create()
            .GrantLogging()
            .GrantHostMessageWrite()
            .WithFuel(100_000)
            .WithMaxHostCalls(1_000)
            .WithWallTime(TimeSpan.FromSeconds(10))
            .Build();
}
