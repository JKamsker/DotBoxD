using DotBoxD.Capabilities;
using DotBoxD.Kernels.Bindings;
using DotBoxD.Kernels.Model;
using DotBoxD.Kernels.Policies;
using DotBoxD.Kernels.Sandbox;
using DotBoxD.Kernels.Serialization.Json.Hosting;
using DotBoxD.Plugins.Policies;
using DotBoxD.Plugins.Runtime;
using Grant = DotBoxD.Capabilities.CapabilityGrant;
using Request = DotBoxD.Capabilities.CapabilityRequest;
using SandboxHost = DotBoxD.Hosting.Execution.SandboxHost;

namespace DotBoxD.Kernels.Tests.Capabilities;

/// <summary>
/// A shared grant scoped to a resource or action must never authorize an IR binding call that did not
/// check that resource and action.
/// </summary>
public sealed class IrResourceScopingTests
{
    private static readonly PluginIdentity Identity = new("scoped", "1");

    public static TheoryData<ExecutionMode> Modes => new() { ExecutionMode.Interpreted, ExecutionMode.Compiled };

    [Theory]
    [MemberData(nameof(Modes))]
    public async Task MessageGrantScopedToOneChannelAuthorizesOnlyThatTarget(ExecutionMode mode)
    {
        var grant = new Grant(PluginMessageBindings.CapabilityId, "channel-a", [PluginMessageBindings.SendAction]);
        var sink = new InMemoryPluginMessageSink();

        Assert.True((await RunAsync(sink, grant, MessageModule("channel-a"), mode)).Succeeded);
        var denied = await RunAsync(sink, grant, MessageModule("channel-b"), mode);
        Assert.False(denied.Succeeded);
        Assert.Equal(SandboxErrorCode.PermissionDenied, denied.Error!.Code);
        Assert.Equal("channel-a", Assert.Single(sink.Messages).TargetId);
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public async Task MessageGrantForAnotherActionIsDenied(ExecutionMode mode)
    {
        var grant = new Grant(PluginMessageBindings.CapabilityId, "channel-a", ["receive"]);
        var sink = new InMemoryPluginMessageSink();

        Assert.False((await RunAsync(sink, grant, MessageModule("channel-a"), mode)).Succeeded);
        Assert.Empty(sink.Messages);
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public async Task BindingWithoutNaturalResourceRequiresInvokeOnItsBindingId(ExecutionMode mode)
    {
        var sink = new InMemoryPluginMessageSink();

        var otherResource = await RunAsync(sink, new Grant("log.write", "channel-a", ["send"]), LogModule(), mode);
        Assert.False(otherResource.Succeeded);
        Assert.Equal(SandboxErrorCode.PermissionDenied, otherResource.Error!.Code);
        Assert.False((await RunAsync(sink, new Grant("log.write", "log.info", ["write"]), LogModule(), mode)).Succeeded);
        Assert.True((await RunAsync(sink, new Grant("log.write", "log.info", [SandboxContext.BindingInvokeAction]), LogModule(), mode)).Succeeded);
        Assert.True((await RunAsync(sink, new Grant("log.write"), LogModule(), mode)).Succeeded);
    }

    [Fact]
    public void GetCapabilityRequiresAnUnscopedGrantWhileResourceAdmissionDoesNot()
    {
        var shared = new CapabilityPolicy(Identity, 1, [new Request("test.op")], [new Grant("test.op", "r", ["a"])]);
        var policy = SandboxPolicyBuilder.Create().WithCapabilityPolicy(shared).Grant("test.op", new { }).Build();
        using var context = new SandboxContext(
            SandboxRunId.New(), policy, new ResourceMeter(policy.ResourceLimits), new BindingRegistry([]),
            new InMemoryAuditSink(), CancellationToken.None, capabilitySession: new CapabilitySession(Identity, 1));

        Assert.Throws<SandboxRuntimeException>(() => context.GetCapability("test.op"));
        Assert.NotNull(context.GetCapabilityForResource("test.op"));
        Assert.True(context.AuthorizeCapability("test.op", "r", "a").Allowed);
        Assert.False(context.AuthorizeCapability("test.op", "other", "a").Allowed);
    }

    private static async Task<SandboxExecutionResult> RunAsync(
        InMemoryPluginMessageSink sink,
        Grant grant,
        string moduleJson,
        ExecutionMode mode)
    {
        const string asyncId = "dotboxd.runtime.async";
        var shared = new CapabilityPolicy(Identity, 1, [new Request(grant.Id), new Request(asyncId)], [grant, new Grant(asyncId)]);
        using var host = SandboxHost.Create(builder =>
        {
            builder.AddDefaultPureBindings();
            builder.AddPluginMessageBindings(sink);
            builder.AddLogBindings();
            builder.UseInterpreter();
            builder.UseCompilerIfAvailable();
        });
        var module = await host.ImportJsonAsync(moduleJson);
        var policy = SandboxPolicyBuilder.Create().WithCapabilityPolicy(shared).GrantLogging()
            .GrantHostMessageWrite().WithFuel(10_000).Build();
        var plan = await host.PrepareAsync(module, policy);
        return await host.ExecuteAsync(plan, "main", SandboxValue.Unit, new SandboxExecutionOptions
        {
            Mode = mode,
            AllowFallbackToInterpreter = false,
            CapabilitySession = new CapabilitySession(Identity, 1)
        });
    }

    private static string MessageModule(string target) => Module(PluginMessageBindings.CapabilityId,
        $$"""{ "call": "host.message.send", "args": [{ "string": "{{target}}" }, { "string": "hello" }] }""");

    private static string LogModule() => Module("log.write", """{ "call": "log.info", "args": [{ "string": "hello" }] }""");

    private static string Module(string capability, string call) => $$"""
        {
          "id": "scoped", "version": "1.0.0",
          "capabilityRequests": [{ "id": "{{capability}}" }],
          "functions": [{
            "id": "main", "visibility": "entrypoint", "parameters": [], "returnType": "Unit",
            "body": [{ "op": "return", "value": {{call}} }]
          }]
        }
        """;
}
