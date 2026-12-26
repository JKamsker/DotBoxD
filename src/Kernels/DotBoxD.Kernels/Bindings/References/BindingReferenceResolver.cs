using System.Numerics;
using DotBoxD.Kernels.Model;

namespace DotBoxD.Kernels.Bindings;

/// <summary>
/// Extends the bindings each function calls itself with those it reaches through other functions. Functions that call
/// each other in a cycle reach the same bindings, so they are resolved as one group (Tarjan's algorithm), after every
/// group they call. Each call is then followed once, however long the chain of calls is.
/// </summary>
/// <remarks>
/// Iterative, because a chain of calls can be as long as the module has functions. Bindings are numbered and kept as
/// one bit each, because every call merges all bindings the called function reaches.
/// </remarks>
internal sealed class BindingReferenceResolver(
    int[][] direct,
    int[][] callees,
    int bindingCount,
    long maxReferences,
    CancellationToken cancellationToken)
{
    /// <summary>Most references a module being prepared may have, summed over its functions.</summary>
    public const long MaxPreparedReferences = 1_000_000;

    private const int BitsPerWord = 64;

    private readonly ulong[]?[] _resolved = new ulong[]?[direct.Length];
    private readonly int[] _order = new int[direct.Length];
    private readonly int[] _lowest = new int[direct.Length];
    private readonly Stack<(int Function, int NextCallee)> _path = new();
    private readonly Stack<int> _unresolved = new();
    private int _visited;
    private long _references;

    /// <summary>Returns a bit per binding for each function; functions of one group share their array.</summary>
    public ulong[][] Resolve()
    {
        for (var function = 0; function < direct.Length; function++)
        {
            if (_order[function] == 0)
            {
                ResolveFrom(function);
            }
        }

        return _resolved!;
    }

    private void ResolveFrom(int root)
    {
        Visit(root);
        while (_path.TryPop(out var current))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var (function, next) = current;
            if (next < callees[function].Length)
            {
                _path.Push((function, next + 1));
                var callee = callees[function][next];
                if (_order[callee] == 0)
                {
                    Visit(callee);
                }
                else if (_resolved[callee] is null)
                {
                    _lowest[function] = Math.Min(_lowest[function], _order[callee]);
                }

                continue;
            }

            if (_lowest[function] == _order[function])
            {
                ResolveGroup(function);
            }

            if (_path.TryPeek(out var caller))
            {
                _lowest[caller.Function] = Math.Min(_lowest[caller.Function], _lowest[function]);
            }
        }
    }

    private void Visit(int function)
    {
        _order[function] = _lowest[function] = ++_visited;
        _unresolved.Push(function);
        _path.Push((function, 0));
    }

    private void ResolveGroup(int first)
    {
        var members = new List<int>();
        int member;
        do
        {
            member = _unresolved.Pop();
            members.Add(member);
        }
        while (member != first);

        var references = new ulong[(bindingCount + BitsPerWord - 1) / BitsPerWord];
        foreach (var function in members)
        {
            foreach (var binding in direct[function])
            {
                references[binding / BitsPerWord] |= 1UL << (binding % BitsPerWord);
            }

            foreach (var callee in callees[function])
            {
                // A callee without a result is in this group.
                if (_resolved[callee] is { } reached)
                {
                    Merge(references, reached);
                }
            }
        }

        CountReferences(references, members.Count);
        foreach (var function in members)
        {
            _resolved[function] = references;
        }
    }

    private void Merge(ulong[] references, ulong[] reached)
    {
        cancellationToken.ThrowIfCancellationRequested();
        for (var word = 0; word < references.Length; word++)
        {
            references[word] |= reached[word];
        }
    }

    private void CountReferences(ulong[] references, int functions)
    {
        long count = 0;
        foreach (var word in references)
        {
            count += BitOperations.PopCount(word);
        }

        _references += count * functions;
        if (_references > maxReferences)
        {
            throw new SandboxValidationException([new SandboxDiagnostic(
                "E-IR-LIMIT",
                $"functions reach more than {maxReferences} bindings, counting a binding for each function that reaches it")]);
        }
    }
}
