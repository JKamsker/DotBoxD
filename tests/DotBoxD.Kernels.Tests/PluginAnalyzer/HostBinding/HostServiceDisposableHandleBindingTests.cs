using DotBoxD.Kernels.Model;
using DotBoxD.Kernels.Policies;
using DotBoxD.Kernels.Sandbox;
using DotBoxD.Services.Attributes;

namespace DotBoxD.Kernels.Tests.PluginAnalyzer.HostBinding
{
    // A handle contract extends IAsyncDisposable so its RPC proxy can release the host-side instance. Disposal is
    // connection lifetime, so sandbox binding registration must skip it instead of demanding [HostBinding].
    public sealed class HostServiceDisposableHandleBindingTests
    {
        private static readonly SourceSpan Span = new(1, 1);

        [Fact]
        public async Task Disposable_handle_contract_registers_and_runs_its_bound_methods()
        {
            using var host = SandboxHost.Create(
                builder => builder.AddBindingsFrom<DisposableProbe.IProbeWorld>(new DisposableProbe.ProbeWorld()));
            var plan = await host.PrepareAsync(Module(HandleBindingId(nameof(DisposableProbe.IProbeHandle.GetValue))), Policy());

            var result = await host.ExecuteAsync(
                plan,
                "main",
                SandboxValue.Unit,
                new SandboxExecutionOptions { Mode = ExecutionMode.Interpreted });

            Assert.True(result.Succeeded, result.Error?.SafeMessage);
            Assert.Equal(SandboxValue.FromInt32(42), result.Value);
        }

        [Fact]
        public async Task Disposable_handle_contract_does_not_expose_dispose_as_a_binding()
        {
            using var host = SandboxHost.Create(
                builder => builder.AddBindingsFrom<DisposableProbe.IProbeWorld>(new DisposableProbe.ProbeWorld()));

            var error = await Assert.ThrowsAsync<SandboxValidationException>(async () =>
                await host.PrepareAsync(Module(HandleBindingId(nameof(IAsyncDisposable.DisposeAsync))), Policy()));

            Assert.Contains(HandleBindingId(nameof(IAsyncDisposable.DisposeAsync)), error.Message, StringComparison.Ordinal);
        }

        private static string HandleBindingId(string method)
            => $"host.{typeof(DisposableProbe.IProbeHandle).FullName}.{method}";

        private static SandboxPolicy Policy()
            => SandboxPolicyBuilder.Create()
                .Grant("probe.read.disposable.value", new { }, SandboxEffect.HostStateRead)
                .WithFuel(1_000)
                .WithMaxHostCalls(10)
                .WithWallTime(TimeSpan.FromSeconds(1))
                .Build();

        private static SandboxModule Module(string bindingId)
            => new(
                "disposable-host-service-handle-binding-probe",
                SemVersion.One,
                SemVersion.One,
                [],
                [
                    new SandboxFunction(
                        "main",
                        true,
                        [],
                        SandboxType.I32,
                        [
                            new ReturnStatement(
                                new CallExpression(
                                    bindingId,
                                    [new LiteralExpression(SandboxValue.FromString("probe-42"), Span)],
                                    null,
                                    Span),
                                Span)
                        ])
                ],
                new Dictionary<string, string>(StringComparer.Ordinal));
    }
}

namespace DotBoxD.Kernels.Tests.PluginAnalyzer.HostBinding.DisposableProbe
{
    [RpcService(Name = "HostServiceDisposableProbeHandle")]
    public interface IProbeHandle : IAsyncDisposable
    {
        [HostCapability("probe.read.disposable.value", HostBindingEffect.HostStateRead)]
        int GetValue();
    }

    [RpcService(Name = "HostServiceDisposableProbeWorld")]
    public interface IProbeWorld
    {
        [HostCapability("probe.read.disposable.handle", HostBindingEffect.HostStateRead)]
        IProbeHandle GetHandle(string id);
    }

    public sealed class ProbeWorld : IProbeWorld
    {
        public IProbeHandle GetHandle(string id) => new ProbeHandle(id);

        private sealed class ProbeHandle(string id) : IProbeHandle
        {
            public int GetValue() => id == "probe-42" ? 42 : 0;

            public ValueTask DisposeAsync() => ValueTask.CompletedTask;
        }
    }
}
