using System.Numerics;
using DotBoxD.Kernels.Model;

namespace DotBoxD.Kernels.Bindings;

public static class BindingReferenceCollector
{
    public static IReadOnlySet<string> Collect(SandboxModule module, IBindingCatalog bindings)
    {
        var all = new HashSet<string>(StringComparer.Ordinal);
        foreach (var references in CollectByFunction(module, bindings).Values)
        {
            all.UnionWith(references);
        }

        return all;
    }

    public static IReadOnlySet<string> Collect(SandboxModule module, IBindingCatalog bindings, string? entrypoint)
    {
        if (entrypoint is null)
        {
            return Collect(module, bindings);
        }

        var references = CollectByFunction(module, bindings);
        return references.TryGetValue(entrypoint, out var ids)
            ? ids
            : throw new ArgumentException("Entrypoint must identify a function in the module.", nameof(entrypoint));
    }

    public static IReadOnlyDictionary<string, IReadOnlySet<string>> CollectByFunction(
        SandboxModule module,
        IBindingCatalog bindings)
        => CollectByFunction(module, bindings, long.MaxValue, CancellationToken.None);

    /// <summary>Refuses a module whose functions reach more than the maximum in total.</summary>
    internal static IReadOnlyDictionary<string, IReadOnlySet<string>> CollectByFunction(
        SandboxModule module,
        IBindingCatalog bindings,
        long maxReferences,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(module);
        ArgumentNullException.ThrowIfNull(bindings);

        var collector = new ModuleBindingReferenceCollector(module, bindings, cancellationToken);
        return collector.Collect(maxReferences);
    }

    private static Dictionary<string, int> FunctionIndexes(IReadOnlyList<SandboxFunction> functions)
    {
        var indexes = new Dictionary<string, int>(functions.Count, StringComparer.Ordinal);
        for (var i = 0; i < functions.Count; i++)
        {
            indexes.Add(functions[i].Id, i);
        }

        return indexes;
    }

    private static bool IsCollectionCall(string name)
        => DotBoxD.Kernels.Sandbox.SandboxCollectionFuel.IsCollectionIntrinsic(name) ||
           name is "record.new" or "record.get";

    private sealed class ModuleBindingReferenceCollector
    {
        private readonly IBindingCatalog _bindings;
        private readonly CancellationToken _cancellationToken;
        private readonly IReadOnlyList<SandboxFunction> _functions;
        private readonly Dictionary<string, int> _functionIndexes;
        private readonly Dictionary<string, int> _bindingIndexes = new(StringComparer.Ordinal);
        private readonly List<string> _bindingIds = [];

        public ModuleBindingReferenceCollector(
            SandboxModule module,
            IBindingCatalog bindings,
            CancellationToken cancellationToken)
        {
            _cancellationToken = cancellationToken;
            _bindings = bindings;
            _functions = module.Functions;
            _functionIndexes = FunctionIndexes(module.Functions);
        }

        public IReadOnlyDictionary<string, IReadOnlySet<string>> Collect(long maxReferences)
        {
            var direct = new int[_functions.Count][];
            var callees = new int[_functions.Count][];
            for (var i = 0; i < _functions.Count; i++)
            {
                var found = new Found([], []);
                CollectBlock(_functions[i].Body, found);
                direct[i] = [.. found.Bindings];
                callees[i] = [.. found.Callees];
            }

            var resolved = new BindingReferenceResolver(
                direct, callees, _bindingIds.Count, maxReferences, _cancellationToken).Resolve();
            var references = new Dictionary<string, IReadOnlySet<string>>(_functions.Count, StringComparer.Ordinal);
            for (var i = 0; i < _functions.Count; i++)
            {
                _cancellationToken.ThrowIfCancellationRequested();
                references.Add(_functions[i].Id, BindingIds(resolved[i]));
            }

            return references;
        }

        private HashSet<string> BindingIds(ulong[] references)
        {
            var ids = new HashSet<string>(StringComparer.Ordinal);
            for (var word = 0; word < references.Length; word++)
            {
                for (var bits = references[word]; bits != 0; bits &= bits - 1)
                {
                    ids.Add(_bindingIds[(word * 64) + BitOperations.TrailingZeroCount(bits)]);
                }
            }

            return ids;
        }

        private int BindingIndex(string id)
        {
            if (!_bindingIndexes.TryGetValue(id, out var index))
            {
                index = _bindingIds.Count;
                _bindingIndexes.Add(id, index);
                _bindingIds.Add(id);
            }

            return index;
        }

        private bool CollectStatement(Statement statement, Found found)
        {
            ModuleWalk.Enter(_cancellationToken);
            switch (statement)
            {
                case AssignmentStatement assignment:
                    CollectExpression(assignment.Value, found);
                    return false;
                case ReturnStatement ret:
                    CollectExpression(ret.Value, found);
                    return true;
                case ExpressionStatement expression:
                    CollectExpression(expression.Value, found);
                    return false;
                case IfStatement branch:
                    CollectExpression(branch.Condition, found);
                    var thenReturns = CollectBlock(branch.Then, found);
                    var elseReturns = CollectBlock(branch.Else, found);
                    return thenReturns && elseReturns;
                case WhileStatement loop:
                    CollectExpression(loop.Condition, found);
                    CollectBlock(loop.Body, found);
                    return false;
                case ForRangeStatement range:
                    CollectExpression(range.Start, found);
                    CollectExpression(range.End, found);
                    CollectBlock(range.Body, found);
                    return false;
                default:
                    return false;
            }
        }

        private bool CollectBlock(IReadOnlyList<Statement> statements, Found found)
        {
            var alwaysReturns = false;
            foreach (var statement in statements)
            {
                if (alwaysReturns)
                {
                    continue;
                }

                alwaysReturns = CollectStatement(statement, found);
            }

            return alwaysReturns;
        }

        private void CollectExpression(Expression expression, Found found)
        {
            ModuleWalk.Enter(_cancellationToken);
            if (expression is CallExpression call)
            {
                foreach (var argument in call.Arguments)
                {
                    CollectExpression(argument, found);
                }

                if (IsCollectionCall(call.Name))
                {
                    return;
                }

                if (_functionIndexes.TryGetValue(call.Name, out var callee))
                {
                    found.Callees.Add(callee);
                }
                else if (_bindings.TryGet(call.Name, out _))
                {
                    found.Bindings.Add(BindingIndex(call.Name));
                }
            }
            else if (expression is UnaryExpression unary)
            {
                CollectExpression(unary.Operand, found);
            }
            else if (expression is BinaryExpression binary)
            {
                CollectExpression(binary.Left, found);
                CollectExpression(binary.Right, found);
            }
        }

        /// <summary>What one function calls itself, by index.</summary>
        private readonly record struct Found(HashSet<int> Bindings, HashSet<int> Callees);
    }
}
