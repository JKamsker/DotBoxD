using System.Collections.Immutable;

namespace DotBoxD.UI.Runtime;

internal sealed class UiBindings(UiPackage package, UiPolicy policy, UiKernelRunner kernels)
{
    // Last input/result per pure binding kernel. Every commit re-evaluates all bindings, so without this
    // each state write re-ran every bound kernel (each with a full run budget) even when its input slot
    // did not change. Kernels that call non-pure host bindings are never memoized.
    private readonly Dictionary<int, (UiValue? Input, UiValue Output)> _memo = [];
    private ImmutableArray<UiNode> _nodes = package.Nodes;
    private ImmutableArray<UiPropertyValue> _current = [];
    public ImmutableArray<UiPropertyValue> Current => _current;

    public async ValueTask<ImmutableArray<UiPropertyValue>> EvaluateAsync(
        IReadOnlyDictionary<int, UiValue> state,
        CancellationToken cancellationToken)
    {
        var values = ImmutableArray.CreateBuilder<UiPropertyValue>();
        var derived = new Dictionary<int, UiValue>();
        foreach (var node in _nodes)
        {
            foreach (var property in node.Properties)
            {
                UiValue value;
                if (property.Literal is { } literal)
                {
                    value = literal;
                }
                else if (property.StateSlotId != 0)
                {
                    value = state[property.StateSlotId];
                }
                else if (!derived.TryGetValue(property.BindingKernelId, out value!))
                {
                    value = await ExecuteAsync(property.BindingKernelId, state, cancellationToken).ConfigureAwait(false);
                    derived.Add(property.BindingKernelId, value);
                }

                UiValueValidator.Validate(value, policy);
                values.Add(new UiPropertyValue(node.Id, property.Id, value));
            }
        }

        var result = values.ToImmutable();
        UiMaterializationValidator.Validate(_nodes.Length, result, policy);
        return result;
    }

    public ImmutableArray<UiPropertyValue> Changes(ImmutableArray<UiPropertyValue> next)
    {
        var changes = ImmutableArray.CreateBuilder<UiPropertyValue>();
        for (var i = 0; i < next.Length; i++)
        {
            if (i >= _current.Length || _current[i] != next[i])
            {
                changes.Add(next[i]);
            }
        }

        return changes.ToImmutable();
    }

    public void Commit(ImmutableArray<UiPropertyValue> next) => _current = next;
    public UiPropertyValue GetCurrent(int nodeId, UiPropertyId propertyId)
        => _current.Single(p => p.NodeId == nodeId && p.PropertyId == propertyId);
    public void Clear()
    {
        _nodes = [];
        _current = [];
        _memo.Clear();
    }

    private async ValueTask<UiValue> ExecuteAsync(
        int kernelId,
        IReadOnlyDictionary<int, UiValue> state,
        CancellationToken cancellationToken)
    {
        if (!kernels.TryGetPureInputSlot(kernelId, out var inputSlotId))
        {
            return await kernels.ExecuteAsync(kernelId, state, cancellationToken).ConfigureAwait(false);
        }

        var input = inputSlotId == 0 ? null : state[inputSlotId];
        if (_memo.TryGetValue(kernelId, out var cached) && Equals(cached.Input, input))
        {
            return cached.Output;
        }

        var output = await kernels.ExecuteAsync(kernelId, state, cancellationToken).ConfigureAwait(false);
        _memo[kernelId] = (input, output);
        return output;
    }
}
