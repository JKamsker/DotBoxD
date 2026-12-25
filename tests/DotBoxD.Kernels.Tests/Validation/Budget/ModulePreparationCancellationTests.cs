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
