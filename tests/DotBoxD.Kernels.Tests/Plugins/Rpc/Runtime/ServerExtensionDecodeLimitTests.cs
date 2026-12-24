using DotBoxD.Kernels.Model;
using DotBoxD.Kernels.Sandbox;
using DotBoxD.Plugins;

namespace DotBoxD.Kernels.Tests.Plugins.Rpc;

/// <summary>
/// Regression: server extension arguments arrive from an untrusted plugin. Decoding used to allocate every
/// string and collection bounded only by the payload (frame) size, and only then let the kernel's input
/// metering reject it. The kernel's resource limits now bound the payload and each value while decoding.
/// </summary>
public sealed class ServerExtensionDecodeLimitTests
{
    private static readonly ResourceLimits Limits = new(
        MaxStringLength: 64,
        MaxTotalStringBytes: 800,
        MaxListLength: 8,
        MaxMapEntries: 4,
        MaxCollectionDepth: 2,
        MaxTotalCollectionElements: 16);

    [Fact]
    public void Arguments_within_the_limits_decode()
    {
        var payload = Encode(
            KernelRpcValue.String(new string('a', 64)),
            KernelRpcValue.List([KernelRpcValue.Int32(1), KernelRpcValue.List([KernelRpcValue.Int32(2)])]));

        var decoded = KernelRpcBinaryCodec.DecodeArguments(payload, Limits);

        Assert.Equal(2, decoded.Length);
    }

    [Fact]
    public void An_oversized_string_is_rejected_without_being_materialized()
    {
        var payload = Encode(KernelRpcValue.String(new string('x', 60_000)));
        var limits = Limits with { MaxTotalStringBytes = 1_000_000 };
        _ = Assert.Throws<FormatException>(() => KernelRpcBinaryCodec.DecodeArguments(payload, limits));

        var before = GC.GetAllocatedBytesForCurrentThread();
        var error = Assert.Throws<FormatException>(() => KernelRpcBinaryCodec.DecodeArguments(payload, limits));
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.Contains("string length", error.Message, StringComparison.Ordinal);
        Assert.True(allocated < 16 * 1024, $"Rejecting the string allocated {allocated} bytes.");
    }

    [Theory]
    [MemberData(nameof(OverLimitArguments))]
    public void Values_over_the_kernel_limits_are_rejected_while_decoding(string limit, KernelRpcValue value)
    {
        var error = Assert.Throws<FormatException>(() => KernelRpcBinaryCodec.DecodeArguments(Encode(value), Limits));

        Assert.Contains(limit, error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_payload_larger_than_the_limits_could_encode_is_rejected_before_decoding()
    {
        var payload = new byte[256 * 1024];

        var error = Assert.Throws<FormatException>(() => KernelRpcBinaryCodec.DecodeArguments(payload, Limits));

        Assert.Contains("larger than", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Installed_server_extensions_decode_rpc_arguments_under_their_policy()
    {
        using var server = PluginServer.Create(
            configureHost: RpcKernelTestPackages.AddKillBinding,
            defaultPolicy: RpcKernelTestPackages.KillPolicy());
        var policy = Policies.SandboxPolicyBuilder.Create()
            .Grant("game.world.monster.write.*", new { }, SandboxEffect.HostStateWrite)
            .WithFuel(100_000)
            .WithMaxHostCalls(10_000)
            .WithMaxListLength(4)
            .Build();
        var kernel = await server.InstallServerExtensionAsync(RpcKernelTestPackages.MonsterKiller(), policy);
        var tooMany = new KernelRpcValue[5];
        Array.Fill(tooMany, KernelRpcValue.Int32(2));

        var error = await Assert.ThrowsAsync<SandboxRuntimeException>(
            () => kernel.InvokeServerExtensionRpcAsync(Encode(KernelRpcValue.List(tooMany))).AsTask());

        Assert.Equal(SandboxErrorCode.InvalidInput, error.Error.Code);
    }

    public static TheoryData<string, KernelRpcValue> OverLimitArguments()
        => new()
        {
            { "list length", KernelRpcValue.List(Ints(9)) },
            { "collection depth", KernelRpcValue.List([KernelRpcValue.List([KernelRpcValue.List([])])]) },
            { "collection element", KernelRpcValue.List([.. Repeat(KernelRpcValue.List(Ints(8)), 2), KernelRpcValue.Int32(0)]) },
            { "total string byte", KernelRpcValue.List([.. Repeat(KernelRpcValue.String(new string('s', 60)), 8)]) },
        };

    private static KernelRpcValue[] Ints(int count)
    {
        var values = new KernelRpcValue[count];
        Array.Fill(values, KernelRpcValue.Int32(1));
        return values;
    }

    private static KernelRpcValue[] Repeat(KernelRpcValue value, int count)
    {
        var values = new KernelRpcValue[count];
        Array.Fill(values, value);
        return values;
    }

    private static byte[] Encode(params KernelRpcValue[] arguments)
        => KernelRpcBinaryCodec.EncodeArguments(arguments);
}
