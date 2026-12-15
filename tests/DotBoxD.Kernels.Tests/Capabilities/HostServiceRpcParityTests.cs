using DotBoxD.Capabilities;
using DotBoxD.Codecs.MessagePack;
using DotBoxD.Kernels.Policies;
using DotBoxD.Kernels.Sandbox;
using DotBoxD.Kernels.Serialization.Json.Hosting;
using DotBoxD.Services.Attributes;
using DotBoxD.Services.Exceptions;
using DotBoxD.Services.Peer;
using DotBoxD.Services.Testing;
using Grant = DotBoxD.Capabilities.CapabilityGrant;
using Request = DotBoxD.Capabilities.CapabilityRequest;
using SandboxHost = DotBoxD.Hosting.Execution.SandboxHost;

namespace DotBoxD.Kernels.Tests.Capabilities;

[RpcService(Name = "Monsters")]
public interface IParityMonsters
{
    [RpcMethod(CapabilityId = HostServiceRpcParityTests.Capability)]
    [HostCapability(HostServiceRpcParityTests.Capability, HostBindingEffect.HostStateRead)]
    [HostBinding(HostServiceRpcParityTests.BindingId, HostServiceRpcParityTests.Capability, SandboxEffect.Cpu | SandboxEffect.HostStateRead)]
    int GetHealth(string id);
}

/// <summary>
/// One service contract authorizes RPC and IR with the same grant: resource = service name and
/// action = wire method name on both paths.
/// </summary>
public sealed class HostServiceRpcParityTests
{
    public const string Capability = "game.monster.read";
    public const string BindingId = "host.monsters.health";
    private static readonly PluginIdentity Identity = new("parity.monsters", "1");

    [Fact]
    public async Task OneRpcShapedGrantAuthorizesTheRpcCallAndTheIrBinding()
    {
        var grant = new Grant(Capability, "Monsters", [nameof(IParityMonsters.GetHealth)]);

        Assert.Equal(42, await CallOverRpcAsync(grant));
        var ir = await RunIrAsync(grant);
        Assert.True(ir.Succeeded, ir.Error?.ToString());
        Assert.Equal(42, Assert.IsType<I32Value>(ir.Value).Value);
    }

    [Fact]
    public async Task BindingIdGrantNoLongerAuthorizesAnRpcShapedHostService()
    {
        var grant = new Grant(Capability, BindingId, [SandboxContext.BindingInvokeAction]);

        await Assert.ThrowsAsync<RemoteServiceException>(() => CallOverRpcAsync(grant));
        var ir = await RunIrAsync(grant);
        Assert.False(ir.Succeeded);
        Assert.Equal(SandboxErrorCode.PermissionDenied, ir.Error!.Code);
    }

    private static async Task<int> CallOverRpcAsync(Grant grant)
    {
        var policy = new CapabilityPolicy(Identity, 1, [new Request(Capability)], [grant]);
        var (host, plugin) = InMemoryRpcChannel.CreatePair();
        var serializer = new MessagePackRpcSerializer();
        await using var server = RpcPeer.Over(host, serializer, new RpcPeerOptions
        {
            InboundCapabilitySession = new CapabilitySession(Identity, 1),
            InboundCapabilityPolicy = policy
        }).Provide<IParityMonsters>(new Monsters()).Start();
        await using var client = RpcPeer.Over(plugin, serializer).Start();
        return client.Get<IParityMonsters>().GetHealth("monster-42");
    }

    private static async Task<SandboxExecutionResult> RunIrAsync(Grant grant)
    {
        var shared = new CapabilityPolicy(Identity, 1, [new Request(Capability)], [grant]);
        using var host = SandboxHost.Create(builder =>
        {
            builder.AddBindingsFrom<IParityMonsters>(new Monsters());
            builder.UseInterpreter();
        });
        var module = await host.ImportJsonAsync($$"""
            {
              "id": "parity", "version": "1.0.0",
              "capabilityRequests": [{ "id": "{{Capability}}" }],
              "functions": [{
                "id": "main", "visibility": "entrypoint", "parameters": [], "returnType": "I32",
                "body": [{ "op": "return", "value": { "call": "{{BindingId}}", "args": [{ "string": "monster-42" }] } }]
              }]
            }
            """);
        var policy = SandboxPolicyBuilder.Create().WithCapabilityPolicy(shared)
            .Grant(Capability, new { }, SandboxEffect.HostStateRead).WithFuel(10_000).Build();
        var plan = await host.PrepareAsync(module, policy);
        return await host.ExecuteAsync(plan, "main", SandboxValue.Unit, new SandboxExecutionOptions
        {
            Mode = ExecutionMode.Interpreted,
            CapabilitySession = new CapabilitySession(Identity, 1)
        });
    }

    private sealed class Monsters : IParityMonsters
    {
        public int GetHealth(string id) => id == "monster-42" ? 42 : 0;
    }
}
