using DotBoxD.Kernels.Bindings;
using DotBoxD.Kernels.Model;
using DotBoxD.Kernels.Sandbox;
using DotBoxD.Kernels.Validation.Bindings;
using DotBoxD.Kernels.Validation.Model;

namespace DotBoxD.Kernels.Validation;

using DotBoxD.Kernels;

public sealed class ModuleValidator
{
    private const string DotBoxDRequiredCapabilitiesMetadataKey = "dotboxd.requiredCapabilities";

    private static readonly IReadOnlySet<string> NoDeclaredOpaqueIdTypes =
        new HashSet<string>(StringComparer.Ordinal);

    public ModuleValidationResult Validate(SandboxModule module, IBindingCatalog bindings, SandboxPolicy? policy = null)
        => ValidateCore(
            module,
            bindings,
            policy?.DeclaredOpaqueIdTypes ?? NoDeclaredOpaqueIdTypes,
            policy,
            CancellationToken.None);

    internal ModuleValidationResult ValidateForPreparation(
        SandboxModule module,
        IBindingCatalog bindings,
        SandboxPolicy policy,
        CancellationToken cancellationToken)
        => ValidateCore(module, bindings, policy.DeclaredOpaqueIdTypes, policy, cancellationToken);

    internal ModuleValidationResult ValidateForCapabilityDiscovery(
        SandboxModule module,
        IBindingCatalog bindings,
        IReadOnlySet<string> declaredOpaqueIdTypes,
        CancellationToken cancellationToken)
        => ValidateCore(module, bindings, declaredOpaqueIdTypes, policy: null, cancellationToken);

    private static ModuleValidationResult ValidateCore(
        SandboxModule module,
        IBindingCatalog bindings,
        IReadOnlySet<string> declaredOpaqueIdTypes,
        SandboxPolicy? policy,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(module);
        ArgumentNullException.ThrowIfNull(bindings);
        cancellationToken.ThrowIfCancellationRequested();

        var diagnostics = new List<SandboxDiagnostic>();
        ModuleBudgetValidator.Validate(module, diagnostics, cancellationToken);
        if (diagnostics.Count > 0)
        {
            return ModuleValidationResult.Failure(diagnostics);
        }

        IReadOnlyDictionary<string, FunctionAnalysis> functions;
        IReadOnlyDictionary<string, IReadOnlySet<string>> bindingReferences;
        IReadOnlySet<string> requiredCapabilities;
        SandboxEffect requiredEffects;
        try
        {
            StructuralValidator.Validate(module, diagnostics, declaredOpaqueIdTypes, cancellationToken);
            if (diagnostics.Count == 0)
            {
                CallDepthValidator.Validate(module, diagnostics, cancellationToken);
            }

            CatalogBindingSignatureValidator.ValidateCatalog(bindings, diagnostics);
            if (diagnostics.Count > 0)
            {
                return ModuleValidationResult.Failure(diagnostics);
            }

            bindingReferences = BindingReferenceCollector.CollectByFunction(
                module, bindings, BindingReferenceResolver.MaxPreparedReferences, cancellationToken);
            CatalogBindingSignatureValidator.ValidateReferenced(module, bindingReferences, bindings, diagnostics);
            if (diagnostics.Count > 0)
            {
                return ModuleValidationResult.Failure(diagnostics);
            }

            var analyzer = new FunctionAnalyzer(module, bindings, diagnostics, declaredOpaqueIdTypes, cancellationToken);
            functions = analyzer.AnalyzeAll();
            cancellationToken.ThrowIfCancellationRequested();
            requiredEffects = RequiredEffects(module, functions);
            requiredCapabilities = RequiredCapabilities(module, bindings, bindingReferences);
            PolicyResolver.Validate(module, bindings, policy, requiredEffects, requiredCapabilities, diagnostics);
            cancellationToken.ThrowIfCancellationRequested();
        }
        catch (SandboxValidationException ex)
        {
            diagnostics.AddRange(ex.Diagnostics);
            return ModuleValidationResult.Failure(diagnostics);
        }
        catch (InsufficientExecutionStackException)
        {
            diagnostics.Add(TooDeep());
            return ModuleValidationResult.Failure(diagnostics);
        }

        return new ModuleValidationResult(
            HasNoErrors(diagnostics),
            diagnostics,
            functions,
            requiredEffects,
            requiredCapabilities,
            bindingReferences);
    }

    internal static SandboxDiagnostic TooDeep()
        => new("E-IR-DEPTH", "the module's calls and expressions nest too deeply to validate");

    private static SandboxEffect RequiredEffects(
        SandboxModule module,
        IReadOnlyDictionary<string, FunctionAnalysis> functions)
    {
        var effects = SandboxEffect.None;
        foreach (var function in module.Functions)
        {
            if (function.IsEntrypoint)
            {
                effects |= functions[function.Id].Effects;
            }
        }

        return effects;
    }

    private static IReadOnlySet<string> RequiredCapabilities(
        SandboxModule module,
        IBindingCatalog bindings,
        IReadOnlyDictionary<string, IReadOnlySet<string>> bindingReferences)
    {
        var required = new HashSet<string>(StringComparer.Ordinal);
        AddModuleRequiredCapabilityMetadata(module, required);
        foreach (var function in module.Functions)
        {
            if (!function.IsEntrypoint)
            {
                continue;
            }

            if (!bindingReferences.TryGetValue(function.Id, out var references))
            {
                continue;
            }

            foreach (var bindingId in references)
            {
                if (!bindings.TryGet(bindingId, out var binding))
                {
                    continue;
                }

                if (binding.RequiredCapability is not null)
                {
                    required.Add(binding.RequiredCapability);
                }

                if (RequiresRuntimeAsync(binding))
                {
                    required.Add(RuntimeCapabilityIds.Async);
                }
            }
        }

        return required;
    }

    private static void AddModuleRequiredCapabilityMetadata(
        SandboxModule module,
        HashSet<string> required)
    {
        if (!module.Metadata.TryGetValue(DotBoxDRequiredCapabilitiesMetadataKey, out var metadata) ||
            string.IsNullOrWhiteSpace(metadata))
        {
            return;
        }

        foreach (var capability in metadata.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            required.Add(capability);
        }
    }

    private static bool RequiresRuntimeAsync(BindingSignature binding)
        => binding.IsAsync || (binding.Effects & SandboxEffect.Concurrency) != 0;

    private static bool HasNoErrors(IReadOnlyList<SandboxDiagnostic> diagnostics)
    {
        for (var i = 0; i < diagnostics.Count; i++)
        {
            if (diagnostics[i].Severity == DiagnosticSeverity.Error)
            {
                return false;
            }
        }

        return true;
    }
}
