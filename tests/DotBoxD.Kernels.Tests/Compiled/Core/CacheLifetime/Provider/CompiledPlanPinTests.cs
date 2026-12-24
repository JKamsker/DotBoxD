using DotBoxD.Kernels.Compiler;
using DotBoxD.Kernels.Model;
using DotBoxD.Kernels.Sandbox;

namespace DotBoxD.Kernels.Tests.Compiled.Core.CacheLifetime;

public sealed class CompiledPlanPinTests
{
    private const int Runs = 5;

    [Fact]
    public async Task A_pinned_plan_remembers_a_compile_failure_instead_of_recompiling_every_run()
    {
        var compiler = new FailingCompiler();
        using var host = CompiledProviderLifetimeFixture.Host(compiler);
        var plan = CompiledProviderLifetimeFixture.Prepare(host);
        using (host.PinCompiled(plan))
        {
            await host.PrecompilePinnedAsync(plan, "main", ExecutionMode.Compiled, CancellationToken.None);
            for (var i = 0; i < Runs; i++)
            {
                var result = await Execute(host, plan);
                Assert.True(result.Succeeded, result.Error?.SafeMessage);
                Assert.Equal(ExecutionMode.Interpreted, result.ActualMode);
            }

            Assert.Equal(1, compiler.Calls);
        }

        // Unpinned plans keep the previous behavior: a failed compile is not cached.
        _ = await Execute(host, plan);
        Assert.Equal(2, compiler.Calls);
    }

    [Fact]
    public async Task A_pinned_plan_materializes_once_and_releases_on_the_last_lease()
    {
        using var host = CompiledProviderLifetimeFixture.Host(CompiledProviderLifetimeFixture.Compiler(custom: false));
        var plan = CompiledProviderLifetimeFixture.Prepare(host);
        var first = host.PinCompiled(plan);
        var second = host.PinCompiled(plan);
        await host.PrecompilePinnedAsync(plan, "main", ExecutionMode.Compiled, CancellationToken.None);
        var materialized = host.CompiledMaterializationCount;
        for (var i = 0; i < Runs; i++)
        {
            CompiledProviderLifetimeFixture.Execute(host, plan);
        }

        Assert.Equal(1, materialized);
        Assert.Equal(materialized, host.CompiledMaterializationCount);

        first.Dispose();
        first.Dispose();
        Assert.True(host.IsCompiledPinned(plan));
        second.Dispose();
        Assert.False(host.IsCompiledPinned(plan));
    }

    private static ValueTask<SandboxExecutionResult> Execute(SandboxHost host, ExecutionPlan plan)
        => host.ExecuteAsync(
            plan,
            "main",
            SandboxValue.FromList([SandboxValue.FromInt32(1), SandboxValue.FromInt32(1)]),
            new SandboxExecutionOptions { Mode = ExecutionMode.Compiled, AllowFallbackToInterpreter = true });

    private sealed class FailingCompiler : ISandboxCompiler
    {
        private int _calls;

        public int Calls => Volatile.Read(ref _calls);

        public ValueTask<CompiledArtifact> CompileAsync(
            ExecutionPlan plan,
            CompileOptions options,
            CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref _calls);
            throw new SandboxRuntimeException(new SandboxError(
                SandboxErrorCode.VerifierFailure,
                "generated code failed verification"));
        }
    }
}
