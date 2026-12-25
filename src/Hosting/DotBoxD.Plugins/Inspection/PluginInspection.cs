using System.Runtime.CompilerServices;
using DotBoxD.Capabilities;
using DotBoxD.Hosting.Execution;
using DotBoxD.Kernels.Bindings;
using DotBoxD.Kernels.Compiler;
using DotBoxD.Kernels.Validation;
using DotBoxD.Kernels.Validation.Model;

namespace DotBoxD.Plugins.Inspection;

/// <summary>
/// Explains validation, capability decisions and backend selection without running anything. Everything here
/// is composed from public primitives: <see cref="ModuleValidator"/>, <see cref="SandboxPolicy"/>,
/// <see cref="CapabilityAuthorizer.Explain"/> and <see cref="HotnessExecutionModeSelector"/>.
/// </summary>
public static class PluginInspection
{
    /// <summary>Most lowered operations one inspection reports.</summary>
    public const int MaxOperations = 100_000;

    /// <summary>
    /// Validates <paramref name="module"/> and explains each capability it requests or requires. When
    /// <paramref name="policy"/> carries a shared capability policy, pass the host's <paramref name="session"/>
    /// to have its grants explained too. To explain a plugin package exactly as an install would decide it, use
    /// <see cref="PluginServer.ExplainInstallAsync"/>.
    /// </summary>
    public static KernelInspection Explain(
        SandboxModule module,
        IBindingCatalog bindings,
        SandboxPolicy policy,
        CapabilitySession? session = null)
    {
        ArgumentNullException.ThrowIfNull(module);
        ArgumentNullException.ThrowIfNull(bindings);
        ArgumentNullException.ThrowIfNull(policy);
        var validation = new ModuleValidator().Validate(module, bindings, policy);
        return Build(module, bindings, policy, session, validation, []);
    }

    /// <summary>
    /// Explains which backend a run of <paramref name="entrypoint"/> starts on. <paramref name="runCount"/> counts
    /// this run and the runs of the same plan and entrypoint before it. For <see cref="ExecutionMode.Auto"/> it
    /// applies the built-in <see cref="HotnessExecutionModeSelector"/>; a custom selector makes its own decision.
    /// A compiled start is a prediction: compilation or verification can still reject the kernel.
    /// </summary>
    public static ExecutionExplanation ExplainExecution(
        ExecutionPlan plan,
        string entrypoint,
        SandboxExecutionOptions options,
        int runCount = 1,
        bool compilerConfigured = true)
    {
        ArgumentNullException.ThrowIfNull(plan);
        ArgumentNullException.ThrowIfNull(entrypoint);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentOutOfRangeException.ThrowIfLessThan(runCount, 1);
        if (!plan.FunctionLookup.TryGetValue(entrypoint, out var function) || !function.IsEntrypoint)
        {
            throw new ArgumentException($"'{entrypoint}' is not an entrypoint of this plan.", nameof(entrypoint));
        }

        var blocked = CompilerBlockedReason(options, compilerConfigured);
        return options.Mode switch
        {
            ExecutionMode.Interpreted => new(ExecutionMode.Interpreted, "The caller selected the interpreter."),
            ExecutionMode.Compiled => ExplainCompiled(options, blocked),
            ExecutionMode.Auto => ExplainAuto(plan, entrypoint, options, runCount, blocked),
            _ => throw new ArgumentException("Unknown execution mode.", nameof(options))
        };
    }

    internal static KernelInspection Build(
        SandboxModule module,
        IBindingCatalog bindings,
        SandboxPolicy policy,
        CapabilitySession? session,
        ModuleValidationResult validation,
        IReadOnlyCollection<string> manifestCapabilities)
    {
        var operations = LoweredOperationCollector.Collect(module, MaxOperations, out var truncated);
        var reachable = ReachableBindings(module, bindings, validation, operations);
        var capabilities = InspectedCapabilityCollector.Collect(
            module, policy, session, validation, reachable, manifestCapabilities);
        return new KernelInspection(
            module.Id,
            validation.Succeeded,
            validation.Diagnostics,
            capabilities,
            reachable,
            policy.ResourceLimits,
            operations,
            truncated);
    }

    // Validation stops before resolving bindings when it finds an error first. The calls in the lowered
    // module are then the best available answer, so a rejected module still names the capabilities it needs.
    private static IReadOnlyList<BindingSignature> ReachableBindings(
        SandboxModule module,
        IBindingCatalog bindings,
        ModuleValidationResult validation,
        IReadOnlyList<LoweredOperation> operations)
    {
        var ids = validation.BindingReferences.Count > 0
            ? module.Functions
                .Where(function => function.IsEntrypoint)
                .SelectMany(function => validation.BindingReferences.GetValueOrDefault(function.Id) ?? Enumerable.Empty<string>())
            : operations.Where(operation => operation.Kind == LoweredOperationCollector.CallKind).Select(operation => operation.Name);
        var reachable = new List<BindingSignature>();
        foreach (var id in ids.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal))
        {
            if (bindings.TryGet(id, out var binding))
            {
                reachable.Add(binding);
            }
        }

        return reachable.AsReadOnly();
    }

    private static ExecutionExplanation ExplainCompiled(SandboxExecutionOptions options, string? blocked)
    {
        if (blocked is null)
        {
            return new(ExecutionMode.Compiled, "The caller selected the compiled backend.");
        }

        return options.AllowFallbackToInterpreter
            ? new(ExecutionMode.Interpreted, $"The caller selected the compiled backend, but {blocked}, so the run falls back to the interpreter.")
            : new(ExecutionMode.Compiled, $"The run will fail: {blocked}, and the caller disabled the interpreter fallback.");
    }

    private static ExecutionExplanation ExplainAuto(
        ExecutionPlan plan,
        string entrypoint,
        SandboxExecutionOptions options,
        int runCount,
        string? blocked)
    {
        if (blocked is not null)
        {
            return new(ExecutionMode.Interpreted, $"Auto uses the interpreter because {blocked}.");
        }

        if (AsyncBinding(plan, entrypoint) is { } binding)
        {
            return new(ExecutionMode.Interpreted, $"Auto uses the interpreter because the reachable binding '{binding}' is asynchronous.");
        }

        var selected = new HotnessExecutionModeSelector()
            .Choose(plan, options, new ModuleHotnessStats(runCount), CompiledCacheStatus.None)
            .Mode;
        return new(selected, selected == ExecutionMode.Interpreted
            ? $"Auto uses the interpreter because run {runCount} is below the compile threshold."
            : $"Auto uses the compiled backend because run {runCount} reached the compile threshold.");
    }

    private static string? CompilerBlockedReason(SandboxExecutionOptions options, bool compilerConfigured)
    {
        if (!compilerConfigured)
        {
            return "the host has no compiler configured";
        }

        if (!RuntimeFeature.IsDynamicCodeSupported)
        {
            return "this runtime does not support dynamic code";
        }

        return options.EnableDebugTrace ? "debug tracing is enabled" : null;
    }

    private static string? AsyncBinding(ExecutionPlan plan, string entrypoint)
        => plan.BindingReferences.TryGetValue(entrypoint, out var ids)
            ? ids.Order(StringComparer.Ordinal).FirstOrDefault(id => plan.Bindings.TryGet(id, out var binding) && binding.IsAsync)
            : null;
}
