using DotBoxD.Kernels.Model;
using DotBoxD.Kernels.Sandbox;

namespace DotBoxD.Kernels.Validation;

using System.Diagnostics.CodeAnalysis;
using DotBoxD.Kernels;

internal sealed class FunctionScope
{
    // Locals are looked up scope by scope, so names are hashed once, in the table that all scopes of a function share.
    // Names chosen to have the same hash would otherwise be compared again in each scope.
    private readonly LocalNames _names;
    private Dictionary<int, SandboxType>? _locals;
    private readonly FunctionScope? _parent;

    private FunctionScope(LocalNames names, Dictionary<int, SandboxType>? locals, FunctionScope? parent)
    {
        _names = names;
        _locals = locals;
        _parent = parent;
    }

    public static FunctionScope FromParameters(IReadOnlyList<Parameter> parameters)
    {
        var names = new LocalNames();
        if (parameters.Count == 0)
        {
            return new FunctionScope(names, locals: null, parent: null);
        }

        var locals = new Dictionary<int, SandboxType>(parameters.Count, IdHash.Instance);
        for (var i = 0; i < parameters.Count; i++)
        {
            var parameter = parameters[i];
            locals.Add(names.IdOf(parameter.Name), parameter.Type);
        }

        return new FunctionScope(names, locals, parent: null);
    }

    // Copy-on-write child scope: writes land in this overlay only and lookups fall
    // back to the parent chain, so a block stores just the locals it introduces or
    // changes instead of copying every visible local.
    public FunctionScope Clone() => new(_names, locals: null, parent: this);

    public void MergeContinuingBranches(
        FunctionScope thenScope,
        bool thenReturns,
        FunctionScope elseScope,
        bool elseReturns,
        List<SandboxDiagnostic> diagnostics,
        SourceSpan span)
    {
        if (thenReturns && elseReturns)
        {
            return;
        }

        if (thenReturns)
        {
            MergeAll(elseScope);
            return;
        }

        if (elseReturns)
        {
            MergeAll(thenScope);
            return;
        }

        if (thenScope._locals is null || elseScope._locals is null)
        {
            return;
        }

        foreach (var (id, type) in thenScope._locals)
        {
            if (elseScope._locals.TryGetValue(id, out var elseType) && elseType == type)
            {
                Set(id, type, diagnostics, span);
            }
        }
    }

    public SandboxType Get(string name, List<SandboxDiagnostic> diagnostics, SourceSpan span)
    {
        if (_names.TryGetId(name, out var id) && TryResolve(id, out var type))
        {
            return type;
        }

        diagnostics.Add(new SandboxDiagnostic("E-LOCAL-UNKNOWN", $"unknown local '{name}'", Span: span));
        return SandboxType.Unit;
    }

    public void Set(string name, SandboxType type, List<SandboxDiagnostic> diagnostics, SourceSpan span)
        => Set(_names.IdOf(name), type, diagnostics, span);

    private void Set(int id, SandboxType type, List<SandboxDiagnostic> diagnostics, SourceSpan span)
    {
        if (TryResolve(id, out var existing) && existing != type)
        {
            diagnostics.Add(new SandboxDiagnostic("E-LOCAL-TYPE", $"local '{_names[id]}' changes type from {existing.ToDisplayString()} to {type.ToDisplayString()}", Span: span));
            return;
        }

        (_locals ??= new Dictionary<int, SandboxType>(IdHash.Instance))[id] = type;
    }

    // The branch is a finished child of this scope, and its Set already checked each type against this scope and its
    // ancestors, which do not change while a branch is analyzed. Looking the names up again would walk every ancestor
    // for every local at every level. Moving the smaller set keeps deep nesting from copying all locals per level.
    private void MergeAll(FunctionScope branchScope)
    {
        var source = branchScope._locals;
        if (source is null)
        {
            return;
        }

        if (_locals is null || _locals.Count < source.Count)
        {
            (_locals, source) = (source, _locals);
        }

        if (source is null)
        {
            return;
        }

        foreach (var (id, type) in source)
        {
            _locals[id] = type;
        }
    }

    private bool TryResolve(int id, [MaybeNullWhen(false)] out SandboxType type)
    {
        for (var scope = this; scope is not null; scope = scope._parent)
        {
            if (scope._locals is not null && scope._locals.TryGetValue(id, out type))
            {
                return true;
            }
        }

        type = null;
        return false;
    }

    /// <summary>
    /// A hash with a random seed. The module decides which ids a scope holds, and by default ids that differ by a
    /// multiple of the table's size all collide.
    /// </summary>
    private sealed class IdHash : IEqualityComparer<int>
    {
        public static readonly IdHash Instance = new();

        public bool Equals(int x, int y) => x == y;

        public int GetHashCode(int id) => HashCode.Combine(id);
    }

    /// <summary>Numbers the local names of one function.</summary>
    private sealed class LocalNames
    {
        private readonly Dictionary<string, int> _ids = new(StringComparer.Ordinal);
        private readonly List<string> _names = [];

        public string this[int id] => _names[id];

        public bool TryGetId(string name, out int id) => _ids.TryGetValue(name, out id);

        public int IdOf(string name)
        {
            if (!_ids.TryGetValue(name, out var id))
            {
                id = _names.Count;
                _ids.Add(name, id);
                _names.Add(name);
            }

            return id;
        }
    }
}
