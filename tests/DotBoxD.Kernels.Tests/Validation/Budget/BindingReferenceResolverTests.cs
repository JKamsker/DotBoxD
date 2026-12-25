using DotBoxD.Kernels.Bindings;
using DotBoxD.Kernels.Model;
using DotBoxD.Kernels.Sandbox;
using DotBoxD.Kernels.Validation;

namespace DotBoxD.Kernels.Tests.Validation.Budget;

public sealed class BindingReferenceResolverTests
{
    private static readonly SourceSpan Span = new(0, 0);

    [Fact]
    public void Every_function_gets_the_bindings_of_all_functions_it_reaches()
    {
        var random = new Random(1489);
        for (var round = 0; round < 500; round++)
        {
            var count = random.Next(1, 12);
            var callees = Enumerable.Range(0, count)
                .Select(_ => Enumerable.Range(0, random.Next(0, 4)).Select(_ => random.Next(count)).Distinct().ToArray())
                .ToArray();
            var bindings = random.Next(1, 150);
            var direct = Enumerable.Range(0, count)
                .Select(_ => Enumerable.Range(0, random.Next(0, 4)).Select(_ => random.Next(bindings)).ToArray())
                .ToArray();
            var expected = Enumerable.Range(0, count)
                .Select(i => Reachable(i, callees).SelectMany(f => direct[f]).Distinct().Order().ToArray())
                .ToArray();

            var resolved = new BindingReferenceResolver(direct, callees, bindings, long.MaxValue, CancellationToken.None).Resolve();

            Assert.Equal(expected, resolved.Select(set => Enumerable.Range(0, bindings).Where(b => (set[b / 64] >> (b % 64) & 1) != 0).ToArray()));
        }
    }

    // Following callers until nothing changed took bindings x bindings x callers steps for a module like this.
    [Fact]
    public void Bindings_that_arrive_one_by_one_are_collected_quickly()
    {
        const int bindings = 400;
        const int callers = 2_000;
        var functions = new List<SandboxFunction>();
        for (var i = 0; i < bindings; i++)
        {
            functions.Add(Function("f" + i, i + 1 < bindings ? ["b" + i, "f" + (i + 1)] : ["b" + i]));
        }

        functions.AddRange(Enumerable.Range(0, callers).Select(static i => Function("c" + i, ["f0"])));
        IReadOnlyDictionary<string, IReadOnlySet<string>> references = null!;

        var elapsed = AdversarialInput.ProcessorTime(() => references = BindingReferenceCollector.CollectByFunction(
            Module(functions), new Catalog(), BindingReferenceResolver.MaxPreparedReferences, CancellationToken.None));

        Assert.InRange(elapsed, TimeSpan.Zero, TimeSpan.FromSeconds(10));
        Assert.Equal(bindings, references["c0"].Count);
        Assert.Single(references["f" + (bindings - 1)]);
    }

    // 80,000 calls between functions that reach 1,500 bindings each: following a call must not copy a set of names.
    [Fact]
    public void Many_calls_between_functions_with_many_bindings_are_collected_quickly()
    {
        const int functions = 400;
        var all = Function("all", [.. Enumerable.Range(0, 1_500).Select(static i => "b" + i)]);
        var module = Module([all, .. Enumerable.Range(0, functions)
            .Select(static i => Function("f" + i, ["all", .. Enumerable.Range(0, i).Select(static j => "f" + j)]))]);
        IReadOnlyDictionary<string, IReadOnlySet<string>> references = null!;

        var elapsed = AdversarialInput.ProcessorTime(() => references = BindingReferenceCollector.CollectByFunction(
            module, new Catalog(), BindingReferenceResolver.MaxPreparedReferences, CancellationToken.None));

        Assert.InRange(elapsed, TimeSpan.Zero, TimeSpan.FromSeconds(5));
        Assert.All(references.Values, static ids => Assert.Equal(1_500, ids.Count));
    }

    [Fact]
    public void A_module_whose_functions_reach_too_many_bindings_is_refused()
    {
        var all = Function("all", [.. Enumerable.Range(0, 1_000).Select(static i => "b" + i)]);
        var module = Module([all, .. Enumerable.Range(0, 1_000).Select(static i => Function("c" + i, ["all"]))]);

        var refused = new ModuleValidator().Validate(module, new Catalog());

        Assert.Equal("E-IR-LIMIT", Assert.Single(refused.Diagnostics).Code);
        Assert.Equal(1_001, BindingReferenceCollector.CollectByFunction(module, new Catalog()).Count);
    }

    [Theory]
    [InlineData(6, true)]
    [InlineData(5, false)]
    public void A_group_counts_its_bindings_for_each_of_its_functions(int maximum, bool accepted)
    {
        var resolver = new BindingReferenceResolver([[0], [1], []], [[1], [2], [0]], 2, maximum, CancellationToken.None);

        Assert.Equal(accepted, Record.Exception(resolver.Resolve) is null);
    }

    private static HashSet<int> Reachable(int start, int[][] callees)
    {
        var reached = new HashSet<int> { start };
        var pending = new Queue<int>(reached);
        while (pending.TryDequeue(out var function))
        {
            foreach (var callee in callees[function].Where(reached.Add))
            {
                pending.Enqueue(callee);
            }
        }

        return reached;
    }

    private static SandboxFunction Function(string id, IReadOnlyList<string> calls)
        => new(id, IsEntrypoint: id == "all", [], SandboxType.Unit,
            [.. calls.Select(static name => new ExpressionStatement(new CallExpression(name, [], null, Span), Span)),
             new ReturnStatement(new LiteralExpression(SandboxValue.Unit, Span), Span)]);

    private static SandboxModule Module(IReadOnlyList<SandboxFunction> functions)
        => new("references", SemVersion.One, SandboxLanguage.CurrentVersion, [], functions, new Dictionary<string, string>());

    private sealed class Catalog : IBindingCatalog
    {
        public IReadOnlyList<BindingSignature> Signatures { get; } = [];

        public string ManifestHash => "references";

        public bool Contains(string id) => id.StartsWith('b');

        public bool TryGet(string id, out BindingSignature binding)
        {
            binding = null!;
            return Contains(id);
        }

        public bool TryGetCapabilityGrantValidator(string capabilityId, out CapabilityGrantValidator validator)
        {
            validator = null!;
            return false;
        }
    }
}
