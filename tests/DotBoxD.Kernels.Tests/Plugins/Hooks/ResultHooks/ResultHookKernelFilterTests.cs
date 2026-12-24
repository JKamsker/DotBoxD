using DotBoxD.Kernels.Model;
using DotBoxD.Kernels.Sandbox;
using DotBoxD.Kernels.Tests._TestSupport;
using DotBoxD.Plugins;
using DotBoxD.Plugins.Runtime;

namespace DotBoxD.Kernels.Tests.Plugins.Hooks;

// A host that lets several plugins register result hooks for one event must be able to decide, per dispatch, whose
// kernels may answer. Without that, the highest-priority hook of any plugin answers for everything.
public sealed class ResultHookKernelFilterTests
{
    private static readonly SourceSpan Span = new(1, 1);

    [Fact]
    public async Task Kernel_filter_skips_rejected_kernels_even_with_a_higher_priority()
    {
        using var server = PluginAddendumTestPolicies.CreateServer();
        using var owner = server.CreateSession();
        using var intruder = server.CreateSession();
        var pipeline = server.Hooks.On<ScoreCtx>(new ScoreAdapter());
        pipeline.UseResult(await owner.InstallAsync(Package("owner-rule", 10)), typeof(ScoreResult), priority: 0);
        pipeline.UseResult(await intruder.InstallAsync(Package("intruder-rule", 99)), typeof(ScoreResult), priority: 1000);

        var unfiltered = await server.Hooks.FireAsync<ScoreCtx, ScoreResult>(new ScoreCtx("perk"));
        var options = new ResultHookDispatchOptions<ScoreResult> { KernelFilter = kernel => ReferenceEquals(kernel.OwnerId, owner) };
        var filtered = await server.Hooks.FireAsync(new ScoreCtx("perk"), options);
        var none = await server.Hooks.FireAsync(
            new ScoreCtx("perk"),
            new ResultHookDispatchOptions<ScoreResult> { KernelFilter = static _ => false });

        Assert.Equal(99, unfiltered?.Score);
        Assert.Equal(10, filtered?.Score);
        Assert.Null(none);
    }

    private static PluginPackage Package(string id, int score)
        => PluginPackage.Create(
            new PluginManifest(
                id,
                $"IEventKernel<{typeof(ScoreCtx).FullName}>",
                ExecutionMode.Interpreted,
                ["Cpu", "Alloc"],
                [],
                [new HookSubscriptionManifest(typeof(ScoreCtx).FullName!, "ScoreKernel") { ResultType = typeof(ScoreResult).FullName }]),
            new SandboxModule(
                id,
                SemVersion.One,
                SemVersion.One,
                [],
                [
                    new SandboxFunction(
                        "ShouldHandle",
                        IsEntrypoint: true,
                        [],
                        SandboxType.Bool,
                        [new ReturnStatement(new LiteralExpression(SandboxValue.FromBool(true), Span), Span)]),
                    new SandboxFunction(
                        "Handle",
                        IsEntrypoint: true,
                        [],
                        SandboxType.Record([SandboxType.Bool, SandboxType.String, SandboxType.I32]),
                        [
                            new ReturnStatement(
                                new LiteralExpression(
                                    SandboxValue.FromRecord([SandboxValue.FromBool(true), SandboxValue.FromString("ok"), SandboxValue.FromInt32(score)]),
                                    Span),
                                Span)
                        ])
                ],
                new Dictionary<string, string>(StringComparer.Ordinal) { ["kernel"] = "ScoreKernel", ["pluginId"] = id }),
            new KernelEntrypoints("ShouldHandle", "Handle"));

    [Hook("test.score", typeof(ScoreResult))]
    private sealed record ScoreCtx(string PerkId);

    private readonly record struct ScoreResult(bool Success, string? Reason, int Score) : IHookResult;

    private sealed class ScoreAdapter : IPluginEventAdapter<ScoreCtx>
    {
        public string EventName => "test.score";

        public IReadOnlyList<Parameter> Parameters => [];

        public IReadOnlyList<SandboxValue> ToSandboxValues(ScoreCtx e) => [];
    }
}
