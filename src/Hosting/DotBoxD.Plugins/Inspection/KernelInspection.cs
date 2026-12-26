using DotBoxD.Capabilities;
using DotBoxD.Kernels.Bindings;
using DotBoxD.Kernels.Model;

namespace DotBoxD.Plugins.Inspection;

/// <summary>One capability a module or package asks for, and what the host's policy decides about it.</summary>
/// <param name="Decision">Whether the policy grants it, and why not when it does not.</param>
/// <param name="Requested">Whether the module lists it as a capability request.</param>
/// <param name="Required">Whether the verified module or the package manifest needs it.</param>
/// <param name="Bindings">Ids of the reachable host bindings that need it.</param>
public sealed record InspectedCapability(
    CapabilityExplanation Decision,
    bool Requested,
    bool Required,
    IReadOnlyList<string> Bindings);

/// <summary>One node of the lowered module, in evaluation-tree order.</summary>
/// <param name="Function">Function that contains the node.</param>
/// <param name="Kind">Node kind, such as <c>return</c>, <c>call</c> or <c>binary</c>.</param>
/// <param name="Name">Called function, operator, variable or local name; literal type for a literal; otherwise empty.</param>
/// <param name="Depth">Nesting depth inside the function body, starting at zero.</param>
/// <param name="Span">Position in the module's own source (its JSON when it was imported), not in the original C#.</param>
public sealed record LoweredOperation(string Function, string Kind, string Name, int Depth, SourceSpan Span);

/// <summary>Read-only explanation of a module against one binding catalog and policy.</summary>
/// <param name="ModuleId">Id of the inspected module.</param>
/// <param name="Accepted">Whether validation accepted it. This is a report, never an authorization token.</param>
/// <param name="Diagnostics">Diagnostics of the validation that decided <paramref name="Accepted"/>.</param>
/// <param name="Capabilities">Requested and required capabilities, ordered by id.</param>
/// <param name="Bindings">
/// Host bindings reachable from an entrypoint, with their cost model, ordered by id. When validation stops before it
/// resolves calls, every binding called in <paramref name="Operations"/> is listed instead.
/// </param>
/// <param name="Limits">Resource limits of the policy.</param>
/// <param name="Operations">Lowered operations, at most 100,000.</param>
/// <param name="OperationsTruncated">Whether operations beyond the limit were left out.</param>
public sealed record KernelInspection(
    string ModuleId,
    bool Accepted,
    IReadOnlyList<SandboxDiagnostic> Diagnostics,
    IReadOnlyList<InspectedCapability> Capabilities,
    IReadOnlyList<BindingSignature> Bindings,
    ResourceLimits Limits,
    IReadOnlyList<LoweredOperation> Operations,
    bool OperationsTruncated)
{
    /// <summary>
    /// The prepared plan when a <see cref="PluginServer"/> accepted the package; otherwise <see langword="null"/>.
    /// It is for <see cref="PluginInspection.ExplainExecution"/> and does not represent an install.
    /// </summary>
    public ExecutionPlan? Plan { get; init; }

    /// <summary>
    /// Permissions the install itself needs from a shared capability policy, such as <c>kernel.install</c> or
    /// <c>event.subscribe</c> for each subscribed event. Empty when the policy has no shared capability policy.
    /// </summary>
    public IReadOnlyList<CapabilityExplanation> InstallPermissions { get; init; } = [];
}

/// <summary>The backend a run starts on, and why.</summary>
/// <param name="SelectedMode">Backend the run starts on.</param>
/// <param name="Reason">Operator-facing sentence. The wording is not a stable contract.</param>
public sealed record ExecutionExplanation(ExecutionMode SelectedMode, string Reason);
