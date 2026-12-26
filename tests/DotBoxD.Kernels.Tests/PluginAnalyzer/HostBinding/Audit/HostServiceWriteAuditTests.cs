using DotBoxD.Kernels.Bindings;
using DotBoxD.Kernels.Model;
using DotBoxD.Kernels.Policies;
using DotBoxD.Kernels.Sandbox;
using DotBoxD.Services.Attributes;

namespace DotBoxD.Kernels.Tests.PluginAnalyzer.HostBinding;

/// <summary>
/// A host write that returned has happened, so its audit must say so even when the call then fails: because the run
/// was cancelled meanwhile, or because the returned value cannot be converted. The failure is recorded as well.
/// </summary>
public sealed class HostServiceWriteAuditTests
{
    internal const string Capability = "probe.audit.write";
    private const string SetId = "probe.write.set";
    private const string SetTaskId = "probe.write.setTask";
    private const string SetNamedId = "probe.write.setNamed";
    private const string SetNamedSlowId = "probe.write.setNamedSlow";
    private const string NextId = "probe.write.next";
    internal const string HandleSetId = "probe.write.handle.set";
    private const string ReadId = "probe.write.read";
    private static readonly SourceSpan Span = new(1, 1);

    public static TheoryData<string, ExecutionMode> CancelledWrites()
    {
        var data = new TheoryData<string, ExecutionMode>();
        foreach (var id in new[] { SetId, SetTaskId, NextId, HandleSetId })
        {
            data.Add(id, ExecutionMode.Interpreted);
            data.Add(id, ExecutionMode.Compiled);
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(CancelledWrites))]
    public async Task Write_that_returned_is_audited_when_the_run_was_cancelled(string bindingId, ExecutionMode mode)
    {
        using var cancellation = new CancellationTokenSource();
        var world = new WriteWorld(cancellation.Cancel);

        var result = await RunAsync(world, bindingId, SandboxType.I32, mode, cancellation.Token);

        Assert.False(result.Succeeded);
        Assert.Equal(SandboxErrorCode.Cancelled, result.Error!.Code);
        Assert.Equal(1, world.Writes);
        AssertWriteThenFailure(result, bindingId, SandboxErrorCode.Cancelled);
    }

    [Theory]
    [InlineData(ExecutionMode.Interpreted)]
    [InlineData(ExecutionMode.Compiled)]
    public async Task Write_that_returned_is_audited_when_its_result_cannot_be_converted(ExecutionMode mode)
    {
        var world = new WriteWorld(static () => { });

        var result = await RunAsync(world, SetNamedId, SandboxType.String, mode, CancellationToken.None);

        Assert.False(result.Succeeded);
        Assert.Equal(SandboxErrorCode.BindingFailure, result.Error!.Code);
        Assert.Equal(1, world.Writes);
        AssertWriteThenFailure(result, SetNamedId, SandboxErrorCode.BindingFailure);
    }

    [Theory]
    [InlineData(ExecutionMode.Interpreted)]
    [InlineData(ExecutionMode.Compiled)]
    public async Task Pending_write_is_audited_when_its_result_cannot_be_converted(ExecutionMode mode)
    {
        var world = new WriteWorld(static () => { });

        var result = await RunAsync(world, SetNamedSlowId, SandboxType.String, mode, CancellationToken.None);

        Assert.Equal(SandboxErrorCode.BindingFailure, result.Error!.Code);
        Assert.Equal(1, world.Writes);
        AssertWriteThenFailure(result, SetNamedSlowId, SandboxErrorCode.BindingFailure);
    }

    // An audit with unsafe text made the interpreter's result check discard the whole trail and report a host failure,
    // although the write had happened.
    [Theory]
    [InlineData(ExecutionMode.Interpreted)]
    [InlineData(ExecutionMode.Compiled)]
    public async Task Write_with_an_unsafe_id_succeeds_and_keeps_its_audit(ExecutionMode mode)
    {
        var world = new WriteWorld(static () => { });

        var result = await RunAsync(world, SetId, SandboxType.I32, mode, CancellationToken.None, "token=abc123\nforged");

        Assert.True(result.Succeeded, result.Error?.SafeMessage);
        Assert.Equal(1, world.Writes);
        var audit = Assert.Single(result.AuditEvents, e => e.BindingId == SetId);
        Assert.True(audit.Success);
        Assert.Equal("entity:[redacted]", audit.ResourceId);
    }

    [Theory]
    [InlineData(ExecutionMode.Interpreted)]
    [InlineData(ExecutionMode.Compiled)]
    public async Task Cancelled_read_still_records_only_its_failure(ExecutionMode mode)
    {
        using var cancellation = new CancellationTokenSource();

        var result = await RunAsync(
            new WriteWorld(cancellation.Cancel), ReadId, SandboxType.I32, mode, cancellation.Token);

        Assert.Equal(SandboxErrorCode.Cancelled, result.Error!.Code);
        var audit = Assert.Single(result.AuditEvents, e => e.BindingId == ReadId);
        Assert.False(audit.Success);
        Assert.Equal("binding failed before emitting audit", audit.Message);
    }

    private static void AssertWriteThenFailure(SandboxExecutionResult result, string bindingId, SandboxErrorCode code)
        => Assert.Collection(
            result.AuditEvents.Where(e => e.Kind == BindingAuditKinds.BindingCall && e.BindingId == bindingId),
            write =>
            {
                Assert.True(write.Success);
                Assert.Equal(SandboxEffect.HostStateWrite, write.Effect);
            },
            failure =>
            {
                Assert.False(failure.Success);
                Assert.Equal(code, failure.ErrorCode);
                Assert.Equal("binding failed after emitting its success audit", failure.Message);
            });

    private static async Task<SandboxExecutionResult> RunAsync(
        IWriteWorld world,
        string bindingId,
        SandboxType returnType,
        ExecutionMode mode,
        CancellationToken cancellationToken,
        string id = "npc-1")
    {
        using var host = SandboxHost.Create(builder =>
        {
            builder.AddBindingsFrom(world);
            builder.UseInterpreter();
            builder.UseCompilerIfAvailable();
        });
        IReadOnlyList<Expression> arguments = bindingId == NextId
            ? []
            : [new LiteralExpression(SandboxValue.FromString(id), Span)];
        var module = new SandboxModule(
            "host-service-write-audit",
            SemVersion.One,
            SemVersion.One,
            [],
            [
                new SandboxFunction(
                    "main",
                    true,
                    [],
                    returnType,
                    [new ReturnStatement(new CallExpression(bindingId, arguments, null, Span), Span)])
            ],
            new Dictionary<string, string>(StringComparer.Ordinal));
        var policy = SandboxPolicyBuilder.Create()
            .Grant(Capability, new { }, SandboxEffect.HostStateRead | SandboxEffect.HostStateWrite)
            .AllowRuntimeAsync()
            .WithFuel(10_000)
            .WithMaxHostCalls(10)
            .WithWallTime(TimeSpan.FromSeconds(30))
            .Build();
        var plan = await host.PrepareAsync(module, policy);
        return await host.ExecuteAsync(
            plan,
            "main",
            SandboxValue.Unit,
            new SandboxExecutionOptions { Mode = mode, AllowFallbackToInterpreter = false },
            cancellationToken);
    }

    public interface IWriteWorld
    {
        [HostBinding(NextId, Capability, SandboxEffect.Cpu | SandboxEffect.HostStateWrite)]
        int Next { get; }

        [HostBinding(SetId, Capability, SandboxEffect.Cpu | SandboxEffect.HostStateWrite)]
        int Set(string id);

        [HostBinding(SetTaskId, Capability, SandboxEffect.Cpu | SandboxEffect.HostStateWrite)]
        ValueTask<int> SetTaskAsync(string id);

        [HostBinding(
            SetNamedId, Capability, SandboxEffect.Cpu | SandboxEffect.Alloc | SandboxEffect.HostStateWrite)]
        string SetNamed(string id);

        [HostBinding(
            SetNamedSlowId, Capability, SandboxEffect.Cpu | SandboxEffect.Alloc | SandboxEffect.HostStateWrite)]
        Task<string> SetNamedSlowAsync(string id);

        [HostBinding(ReadId, Capability, SandboxEffect.Cpu | SandboxEffect.HostStateRead)]
        int Read(string id);

        IWriteAuditHandle Handle(string id);
    }

    private sealed class WriteWorld(Action afterCall) : IWriteWorld, IWriteAuditHandle
    {
        public int Writes { get; private set; }

        public int Next => Write();

        public int Set(string id) => Write();

        public ValueTask<int> SetTaskAsync(string id) => ValueTask.FromResult(Write());

        public string SetNamed(string id)
        {
            Write();
            return null!;
        }

        public async Task<string> SetNamedSlowAsync(string id)
        {
            await Task.Yield();
            return SetNamed(id);
        }

        public int Read(string id)
        {
            afterCall();
            return 1;
        }

        public IWriteAuditHandle Handle(string id) => this;

        public int SetHandle() => Write();

        private int Write()
        {
            Writes++;
            afterCall();
            return Writes;
        }
    }
}

[RpcService]
public interface IWriteAuditHandle
{
    [HostBinding(
        HostServiceWriteAuditTests.HandleSetId,
        HostServiceWriteAuditTests.Capability,
        SandboxEffect.Cpu | SandboxEffect.HostStateWrite)]
    int SetHandle();
}
