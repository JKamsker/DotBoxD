using DotBoxD.Hosting;
using DotBoxD.Kernels.Bindings;
using DotBoxD.Kernels.Model;
using DotBoxD.Kernels.Runtime;
using DotBoxD.Kernels.Sandbox;
using DotBoxD.Kernels.Validation;

namespace DotBoxD.Kernels.Tests.Validation.Budget;

public sealed class ModulePreparationCancellationTests
{
    private const string BindingId = "custom.read";
    private const string CapabilityId = "custom.data.read";
    private const int Calls = 100;
    private static readonly SourceSpan Span = new(0, 0);

    // The first lookups come from collecting binding references, the ones after that from function analysis.
    [Theory]
    [InlineData(10)]
    [InlineData(Calls + 10)]
    public void Validation_stops_at_the_node_where_it_is_cancelled(int cancelAtLookup)
    {
        using var cancellation = new CancellationTokenSource();
        var catalog = new CancellingCatalog(Descriptor().Signature, cancelAtLookup, cancellation);

        Assert.ThrowsAny<OperationCanceledException>(() => new ModuleValidator().ValidateForPreparation(
            Module(), catalog, Policy(), cancellation.Token));

        Assert.Equal(cancelAtLookup, catalog.Lookups);
    }

    [Fact]
    public async Task Cancelling_during_validation_wins_over_the_validation_failure()
    {
        using var cancellation = new CancellationTokenSource();
        using var host = SandboxHost.Create(builder => builder.AddBinding(Descriptor((_, diagnostics) =>
        {
            cancellation.Cancel();
            diagnostics.Add(new SandboxDiagnostic("E-TEST", "refused"));
        })));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () =>
            await host.PrepareAsync(Module(), Policy(), cancellation.Token));
    }

    [Fact]
    public void Hashing_a_module_stops_when_cancelled()
    {
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();

        Assert.ThrowsAny<OperationCanceledException>(() => CanonicalModuleHasher.Hash(Module(), cancellation.Token));
    }

    [Fact]
    public void Building_a_plan_stops_when_cancelled()
    {
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();

        Assert.ThrowsAny<OperationCanceledException>(() => BuildPlan(Module(), cancellation.Token));
    }

    [Fact]
    public void A_plan_too_deep_for_the_stack_is_reported_as_a_validation_error()
    {
        Expression value = new LiteralExpression(SandboxValue.FromInt32(1), Span);
        for (var level = 0; level < 50_000; level++)
        {
            value = new UnaryExpression("-", value, Span);
        }

        var module = Module() with
        {
            Functions = [new SandboxFunction("main", true, [], SandboxType.I32, [new ReturnStatement(value, Span)])]
        };
        Exception? failure = null;
        var thread = new Thread(() => failure = Record.Exception(() => BuildPlan(module, CancellationToken.None)), 512 * 1024);
        thread.Start();
        thread.Join();

        Assert.Equal("E-IR-DEPTH", Assert.Single(Assert.IsType<SandboxValidationException>(failure).Diagnostics).Code);
    }

    // The package is invalid too, so without the token capability discovery would report that instead.
    [Fact]
    public async Task Installing_a_plugin_observes_cancellation_before_it_validates()
    {
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        using var server = DotBoxD.Plugins.PluginServer.Create();
        var package = FireDamagePluginPackage.Create();
        var invalid = package with
        {
            Module = package.Module with
            {
                Functions = [.. package.Module.Functions, new SandboxFunction("broken", false, [], SandboxType.I32, [])]
            }
        };

        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () =>
            await server.InstallAsync(invalid, cancellationToken: cancellation.Token));
    }

    [Fact]
    public async Task Installing_a_plugin_checks_its_size_before_formatting_capability_names()
    {
        using var server = DotBoxD.Plugins.PluginServer.Create();
        var package = FireDamagePluginPackage.Create();
        var request = new CapabilityRequest(new string('c', 500_000), null);
        var oversized = package with
        {
            Module = package.Module with { CapabilityRequests = [.. Enumerable.Repeat(request, 100)] }
        };

        var failure = await Assert.ThrowsAsync<SandboxValidationException>(async () => await server.InstallAsync(oversized));

        Assert.Equal("E-IR-LIMIT", Assert.Single(failure.Diagnostics).Code);
    }

    // A request's token expires with the plan's wall time. If that dropped the preparation, a plan that is slow to
    // prepare would time out on every request.
    [Fact]
    public async Task A_worker_keeps_a_plan_whose_first_request_expired_while_it_was_prepared()
    {
        using var firstRequest = new CancellationTokenSource();
        using var requestingHost = WorkerHost(static () => { });
        var unused = new IfStatement(
            new LiteralExpression(SandboxValue.FromBool(false), Span),
            [new ExpressionStatement(new CallExpression(BindingId, [], GenericType: null, Span), Span)],
            [],
            Span);
        var module = Module() with
        {
            Functions = [new SandboxFunction(
                "main", true, [], SandboxType.Unit, [unused, new ReturnStatement(new LiteralExpression(SandboxValue.Unit, Span), Span)])]
        };
        var plan = await requestingHost.PrepareAsync(module, Policy());
        var preparations = 0;
        using var worker = new SandboxHostWorkerClient(() => WorkerHost(() =>
        {
            preparations++;
            firstRequest.Cancel();
        }));
        var options = new SandboxExecutionOptions { Mode = ExecutionMode.Interpreted };

        var first = await Record.ExceptionAsync(async () =>
            Assert.False((await worker.ExecuteInWorkerAsync(plan, "main", SandboxValue.Unit, options, firstRequest.Token)).Succeeded));
        var second = await worker.ExecuteInWorkerAsync(plan, "main", SandboxValue.Unit, options);

        Assert.True(first is null or OperationCanceledException, first?.ToString());
        Assert.True(second.Succeeded, second.Error?.SafeMessage);
        Assert.Equal(1, preparations);
    }

    private static SandboxHost WorkerHost(Action onPrepare)
        => SandboxHost.Create(builder => builder
            .AddBinding(Descriptor((_, _) => onPrepare()))
            .UseInterpreter());

    private static ExecutionPlan BuildPlan(SandboxModule module, CancellationToken cancellationToken)
        => ExecutionPlanBuilder.Build(
            module,
            Policy(),
            new BindingRegistryBuilder().Build(),
            new Dictionary<string, FunctionAnalysis>(),
            new Dictionary<string, IReadOnlySet<string>>(),
            new byte[32],
            cancellationToken);

    private static BindingDescriptor Descriptor(CapabilityGrantValidator? grantValidator = null)
        => new(
            BindingId,
            SemVersion.One,
            [],
            SandboxType.Unit,
            SandboxEffect.HostStateRead | SandboxEffect.Audit,
            CapabilityId,
            BindingCostModel.Fixed(1),
            AuditLevel.PerCall,
            BindingSafety.ReadOnlyExternal,
            (_, _, _) => ValueTask.FromResult(SandboxValue.Unit),
            CompiledBinding.RuntimeStub(typeof(CompiledRuntime).FullName!, nameof(CompiledRuntime.CallBinding)),
            grantValidator ?? (static (_, _) => { }));

    private static SandboxPolicy Policy()
        => new(
            "cancellation-policy",
            SandboxEffects.Pure | SandboxEffect.HostStateRead | SandboxEffect.Audit,
            [new CapabilityGrant(CapabilityId, new Dictionary<string, string>())],
            new ResourceLimits(MaxFuel: 1_000));

    private static SandboxModule Module()
    {
        var call = new CallExpression(BindingId, [], GenericType: null, Span);
        return new SandboxModule(
            "preparation-cancellation",
            SemVersion.One,
            SandboxLanguage.CurrentVersion,
            [],
            [new SandboxFunction(
                "main",
                IsEntrypoint: true,
                [],
                SandboxType.Unit,
                [.. Enumerable.Repeat<Statement>(new ExpressionStatement(call, Span), Calls - 1), new ReturnStatement(call, Span)])],
            new Dictionary<string, string>());
    }

    private sealed class CancellingCatalog(
        BindingSignature signature,
        int cancelAtLookup,
        CancellationTokenSource cancellation) : IBindingCatalog
    {
        public int Lookups { get; private set; }

        public IReadOnlyList<BindingSignature> Signatures { get; } = [signature];

        public string ManifestHash => "cancelling-catalog";

        public bool Contains(string id) => string.Equals(id, BindingId, StringComparison.Ordinal);

        public bool TryGet(string id, out BindingSignature binding)
        {
            if (++Lookups == cancelAtLookup)
            {
                cancellation.Cancel();
            }

            binding = signature;
            return Contains(id);
        }

        public bool TryGetCapabilityGrantValidator(string capabilityId, out CapabilityGrantValidator validator)
        {
            validator = static (_, _) => { };
            return true;
        }
    }
}
