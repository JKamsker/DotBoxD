using System.Collections.Frozen;

namespace DotBoxD.Kernels.Model;

/// <summary>
/// The run-summary audit fields of one prepared run shape (plan, limits, mode, cache and materialization status)
/// with the per-run usage counters left open. It is built from <see cref="RunSummaryAuditFields.Create(ExecutionPlan, ResourceMeter, ExecutionMode, string, string?, string?, string?, string?, bool)"/>
/// itself, so <see cref="Fields"/> yields the same keys, order and values as that dictionary, while a run only
/// copies its usage counters (formatted when read) instead of building and copying a dictionary of ~36 strings.
/// </summary>
internal sealed class RunSummaryAuditTemplate
{
    // Usage counters in RunSummaryFieldMap's slot order.
    private static readonly string[] UsageKeys =
    [
        "fuelUsed", "loopIterations", "allocatedBytes", "allocationCharged", "hostCalls", "fileBytesRead",
        "fileBytesWritten", "networkBytesRead", "networkBytesWritten", "logEvents", "collectionElements", "stringBytes"
    ];

    internal RunSummaryAuditTemplate(
        ExecutionPlan plan,
        ResourceLimits limits,
        ExecutionMode mode,
        string cacheStatus,
        string? runtimeForm,
        string? cacheKey,
        string? artifactHash,
        string? materializationStatus)
    {
        var reference = RunSummaryAuditFields.Create(
            plan,
            new ResourceMeter(limits),
            mode,
            cacheStatus,
            runtimeForm,
            cacheKey,
            artifactHash,
            materializationStatus);
        Keys = reference.Keys.ToArray();
        StaticValues = new string?[Keys.Length];
        UsageSlots = new int[Keys.Length];
        for (var i = 0; i < Keys.Length; i++)
        {
            UsageSlots[i] = Array.IndexOf(UsageKeys, Keys[i]);
            StaticValues[i] = UsageSlots[i] < 0 ? reference[Keys[i]] : null;
        }

        Index = Keys.Select((key, i) => KeyValuePair.Create(key, i)).ToFrozenDictionary(StringComparer.Ordinal);
        Plan = plan;
        Limits = limits;
        PolicyId = reference["policyId"];
    }

    public ExecutionPlan Plan { get; }

    public ResourceLimits Limits { get; }

    /// <summary>The sanitized policy id, as the fields carry it.</summary>
    public string PolicyId { get; }

    internal string[] Keys { get; }

    internal string?[] StaticValues { get; }

    internal int[] UsageSlots { get; }

    internal FrozenDictionary<string, int> Index { get; }

    /// <summary>The run-summary fields for a run whose usage is <paramref name="budget"/>'s current counters.</summary>
    public IReadOnlyDictionary<string, string> Fields(ResourceMeter budget)
    {
        ArgumentNullException.ThrowIfNull(budget);
        return new RunSummaryFieldMap(
            this,
            [
                budget.FuelUsed, budget.LoopIterations, budget.AllocatedBytes, budget.AllocatedBytes, budget.HostCalls,
                budget.FileBytesRead, budget.FileBytesWritten, budget.NetworkBytesRead, budget.NetworkBytesWritten,
                budget.LogEvents, budget.CollectionElements, budget.StringBytes
            ]);
    }
}
