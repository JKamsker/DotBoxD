using DotBoxD.Kernels.Sandbox;

namespace DotBoxD.Kernels.Validation;

/// <summary>
/// Checks the size, nesting and names of the types that calls result in. What was found out about a type is remembered
/// by reference, so that neither using it again nor wrapping it in a new type walks all of it.
/// </summary>
internal sealed class DerivedTypeChecker
{
    private readonly Dictionary<SandboxType, Facts> _known = new(ReferenceEqualityComparer.Instance);

    public bool IsTooLarge(SandboxType type) => Inspect(type).Nodes > TypeSize.MaxNodes;

    /// <summary>The same answer as <see cref="SandboxType.IsForbidden"/>.</summary>
    public bool IsForbidden(SandboxType type)
    {
        var facts = Inspect(type);
        return facts.HasForbiddenName || facts.Height > SandboxTypeRules.DefaultMaxDepth;
    }

    // Declared types are at most as deep as the module may nest, and a derived type wraps one that passed these checks.
    private Facts Inspect(SandboxType type)
    {
        var arguments = type.Arguments;
        if (arguments.Count == 0)
        {
            return new Facts(Nodes: 1, Height: 0, SandboxType.IsForbiddenName(type.Name));
        }

        if (_known.TryGetValue(type, out var known))
        {
            return known;
        }

        long nodes = 1;
        var height = 0;
        var hasForbiddenName = SandboxType.IsForbiddenName(type.Name);
        for (var i = 0; i < arguments.Count; i++)
        {
            var argument = Inspect(arguments[i]);
            nodes += argument.Nodes;
            height = Math.Max(height, argument.Height + 1);
            hasForbiddenName |= argument.HasForbiddenName;
        }

        // One more than the limit says enough, and cannot overflow however often a type repeats another.
        var facts = new Facts((int)Math.Min(nodes, TypeSize.MaxNodes + 1), height, hasForbiddenName);
        _known.Add(type, facts);
        return facts;
    }

    private readonly record struct Facts(int Nodes, int Height, bool HasForbiddenName);
}
