using System.Collections.Concurrent;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;
using System.Security.Cryptography;
using DotBoxD.Kernels.Compiler;
using DotBoxD.Kernels.Model;
using DotBoxD.Kernels.Runtime;
using DotBoxD.Kernels.Sandbox;
using DotBoxD.Kernels.Verifier;
using DotBoxD.Kernels.Verifier.Generated;

namespace DotBoxD.Hosting.Execution;

internal static class CompiledArtifactGuard
{
    private static readonly VerificationPolicy DefaultVerificationPolicy = VerificationPolicy.BoxedValueDefaults();
    private static readonly IGeneratedAssemblyVerifier Verifier = new GeneratedAssemblyVerifier();

    // The boxed/optimized cache keys for a prepared plan and entrypoint are a pure, deterministic
    // function of the plan identity, the entrypoint, and the static default verification policy.
    // Memoize them so steady-state dispatches do not rebuild and re-hash both cache-key strings on
    // every compiled run. Keep each plan's entrypoint keys only while that plan remains in use,
    // rather than retaining every distinct plan hash and entrypoint for the process lifetime.
    private static readonly ConditionalWeakTable<ExecutionPlan, ConcurrentDictionary<string, ExpectedCacheKeys>> ExpectedCacheKeyCache =
        new();
    private static readonly ManifestMatchRule[] ManifestMatchRules =
    [
        new(static (manifest, _) => manifest.ArtifactVersion == 1),
        new(static (manifest, plan) => StringComparer.Ordinal.Equals(manifest.ModuleHash, plan.ModuleHash)),
        new(static (manifest, plan) => StringComparer.Ordinal.Equals(manifest.PlanHash, plan.PlanHash)),
        new(static (manifest, plan) => StringComparer.Ordinal.Equals(manifest.PolicyHash, plan.PolicyHash)),
        new(static (manifest, plan) => StringComparer.Ordinal.Equals(manifest.BindingManifestHash, plan.BindingManifestHash)),
        new(static (manifest, _) => StringComparer.Ordinal.Equals(manifest.CompilerVersion, CacheKeyBuilder.CompilerVersion)),
        new(static (manifest, _) => StringComparer.Ordinal.Equals(manifest.TypeSystemVersion, CacheKeyBuilder.TypeSystemVersion)),
        new(static (manifest, _) => StringComparer.Ordinal.Equals(manifest.EffectAnalysisVersion, CacheKeyBuilder.EffectAnalysisVersion)),
        new(static (manifest, _) => StringComparer.Ordinal.Equals(manifest.VerifierVersion, DefaultVerificationPolicy.VerifierVersion)),
        new(static (manifest, _) => StringComparer.Ordinal.Equals(manifest.RuntimeFacadeHash, DefaultVerificationPolicy.RuntimeFacadeHash)),
        new(static (manifest, _) => StringComparer.Ordinal.Equals(manifest.LanguageVersion, CacheKeyBuilder.LanguageVersion)),
        new(static (manifest, _) => StringComparer.Ordinal.Equals(manifest.TargetFramework, CacheKeyBuilder.TargetFramework)),
    ];

    public static async ValueTask<MaterializedCompiledArtifact> MaterializeExecutableAsync(
        CompiledArtifact artifact,
        ExecutionPlan plan,
        string entrypoint,
        CancellationToken cancellationToken)
    {
        ValidateExecutableEnvelope(artifact, plan, entrypoint);
        if (artifact.RuntimeForm == CompiledRuntimeFormKind.DynamicMethod)
        {
            throw Invalid("dynamic method artifacts require an independent verifier gate before execution");
        }

        var assemblyBytes = artifact.AssemblyBytesUnsafe;
        var verification = await Verifier
            .VerifyAsync(
                artifact.AssemblyBytesMemory,
                artifact.Manifest,
                DefaultVerificationPolicy.WithExpectedManifest(VerificationManifestIdentity.FromManifest(artifact.Manifest)),
                cancellationToken)
            .ConfigureAwait(false);
        if (!verification.Succeeded)
        {
            throw new SandboxRuntimeException(new SandboxError(
                SandboxErrorCode.VerifierFailure,
                "compiled artifact failed verification"));
        }

        if (!StringComparer.Ordinal.Equals(artifact.AssemblyHash, verification.AssemblyHash))
        {
            throw Invalid("compiled artifact bytes do not match artifact hash");
        }

        var loaded = LoadEntrypoint(assemblyBytes, artifact.AssemblyHash);
        return new MaterializedCompiledArtifact(new CompiledArtifact(
            assemblyBytes,
            artifact.AssemblyHash,
            artifact.Manifest,
            verification,
            loaded.Entrypoint,
            CompiledRuntimeFormKind.LoadedAssembly,
            artifact.CacheStatus,
            artifact.CacheInvalidReason,
            copyAssemblyBytes: false),
            loaded.Context,
            supportsReturnValidationProof: true);
    }

    public static void ValidateExecutableEnvelope(CompiledArtifact artifact, ExecutionPlan plan, string entrypoint)
    {
        EnsureMatchesPlan(artifact, plan, entrypoint);
        EnsureAssemblyBytesMatchHash(artifact);
    }

    public static void ValidateCachedExecutableEnvelope(CompiledArtifact artifact, ExecutionPlan plan, string entrypoint)
        => EnsureMatchesPlan(artifact, plan, entrypoint);

    private static void EnsureMatchesPlan(CompiledArtifact artifact, ExecutionPlan plan, string entrypoint)
    {
        var manifest = artifact.Manifest;
        if (!Enum.IsDefined(artifact.RuntimeForm))
        {
            throw Invalid("compiled artifact runtime form is not supported");
        }

        if (!VerificationMatchesArtifact(artifact, manifest))
        {
            throw Invalid("compiled artifact verification does not match artifact hash");
        }

        if (!RuntimeFormPayloadMatches(artifact))
        {
            throw Invalid(RuntimeFormPayloadMessage(artifact.RuntimeForm));
        }

        if (!ManifestMatchesPlan(manifest, plan))
        {
            throw Invalid("compiled artifact manifest does not match execution plan");
        }

        var expectedFlag = ExpectedOptimizationFlag(manifest.CacheKey, plan, entrypoint);
        if (manifest.OptimizationFlags is not { Count: 1 } optimizationFlags ||
            !StringComparer.Ordinal.Equals(optimizationFlags[0], expectedFlag))
        {
            throw Invalid("compiled artifact optimization flags do not match cache key");
        }
    }

    private static bool VerificationMatchesArtifact(CompiledArtifact artifact, ArtifactManifest manifest)
        => artifact.Verification.Succeeded &&
           StringComparer.Ordinal.Equals(artifact.AssemblyHash, artifact.Verification.AssemblyHash) &&
           StringComparer.Ordinal.Equals(artifact.Verification.VerifierVersion, DefaultVerificationPolicy.VerifierVersion) &&
           StringComparer.Ordinal.Equals(artifact.AssemblyHash, manifest.AssemblyHash);

    private static bool RuntimeFormPayloadMatches(CompiledArtifact artifact)
        => artifact.RuntimeForm switch
        {
            CompiledRuntimeFormKind.LoadedAssembly => artifact.AssemblyBytesMemory.Length != 0,
            CompiledRuntimeFormKind.DynamicMethod => artifact.AssemblyBytesMemory.Length == 0,
            _ => true,
        };

    private static string RuntimeFormPayloadMessage(CompiledRuntimeFormKind runtimeForm)
        => runtimeForm == CompiledRuntimeFormKind.LoadedAssembly
            ? "loaded compiled artifact did not include assembly bytes"
            : "dynamic method artifact must not include assembly bytes";

    private static bool ManifestMatchesPlan(ArtifactManifest manifest, ExecutionPlan plan)
    {
        foreach (var rule in ManifestMatchRules)
        {
            if (!rule.Matches(manifest, plan))
            {
                return false;
            }
        }

        return true;
    }

    private static string ExpectedOptimizationFlag(string cacheKey, ExecutionPlan plan, string entrypoint)
    {
        var expected = ExpectedKeysFor(plan, entrypoint);
        if (cacheKey == expected.BoxedValues)
        {
            return "boxed-values";
        }

        if (cacheKey == expected.Optimized)
        {
            return "opt";
        }

        throw Invalid("compiled artifact cache key does not match execution plan");
    }

    private static ExpectedCacheKeys ExpectedKeysFor(ExecutionPlan plan, string entrypoint)
        => ExpectedCacheKeyCache.GetValue(plan, static _ => new(StringComparer.Ordinal)).GetOrAdd(
            entrypoint,
            static (id, currentPlan) => new ExpectedCacheKeys(
                CacheKeyBuilder.Build(currentPlan, id, DefaultVerificationPolicy, optimize: false),
                CacheKeyBuilder.Build(currentPlan, id, DefaultVerificationPolicy, optimize: true)),
            plan);

    private readonly record struct ExpectedCacheKeys(string BoxedValues, string Optimized);

    private readonly record struct ManifestMatchRule(Func<ArtifactManifest, ExecutionPlan, bool> Matches);

    private static void EnsureAssemblyBytesMatchHash(CompiledArtifact artifact)
    {
        var actual = Convert.ToHexString(SHA256.HashData(artifact.AssemblyBytesMemory.Span)).ToLowerInvariant();
        if (!StringComparer.Ordinal.Equals(actual, artifact.AssemblyHash))
        {
            throw Invalid("compiled artifact bytes do not match artifact hash");
        }
    }

    private static (SandboxCompiledEntrypoint Entrypoint, AssemblyLoadContext Context) LoadEntrypoint(
        byte[] assemblyBytes,
        string assemblyHash)
    {
        var context = new CompiledArtifactLoadContext(assemblyHash);
        var assembly = context.LoadFromStream(new MemoryStream(assemblyBytes, writable: false));
        var type = assembly.GetTypes().Single(t => t.Name.StartsWith("Module_", StringComparison.Ordinal));
        var method = type.GetMethod("Execute", BindingFlags.Public | BindingFlags.Static) ??
            throw new MissingMethodException(type.FullName, "Execute");
        EnsureEntrypointSignature(method);
        // Compile every emitted method to native code now, as part of the install. Left to the first run, that
        // work would happen inside whatever fired the kernel (for a hook, the host's own loop) and before the
        // run's first deadline check, so a large kernel could stall its caller once.
        foreach (var emitted in type.GetMethods(
                     BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.DeclaredOnly))
        {
            System.Runtime.CompilerServices.RuntimeHelpers.PrepareMethod(emitted.MethodHandle);
        }

        return (method.CreateDelegate<SandboxCompiledEntrypoint>(), context);
    }

    private static void EnsureEntrypointSignature(MethodInfo method)
    {
        var parameters = method.GetParameters();
        if (method.ReturnType != typeof(SandboxValue) ||
            parameters.Length != 2 ||
            parameters[0].ParameterType != typeof(SandboxContext) ||
            parameters[1].ParameterType != typeof(SandboxValue))
        {
            throw Invalid("compiled artifact entrypoint does not bind to the current runtime facade");
        }
    }

    private sealed class CompiledArtifactLoadContext(string assemblyHash)
        : AssemblyLoadContext("DotBoxD.Kernels.Generated.Host." + assemblyHash, isCollectible: true)
    {
        protected override Assembly? Load(AssemblyName assemblyName)
        {
            if (MatchesCurrentFacadeAssembly(assemblyName, typeof(SandboxValue).Assembly, out var core))
            {
                return core;
            }

            if (MatchesCurrentFacadeAssembly(assemblyName, typeof(CompiledRuntime).Assembly, out var runtime))
            {
                return runtime;
            }

            return null;
        }

        private static bool MatchesCurrentFacadeAssembly(
            AssemblyName requested,
            Assembly current,
            out Assembly? resolved)
        {
            var currentName = current.GetName();
            if (!string.Equals(requested.Name, currentName.Name, StringComparison.Ordinal))
            {
                resolved = null;
                return false;
            }

            if (!AssemblyName.ReferenceMatchesDefinition(requested, currentName))
            {
                throw Invalid("compiled artifact runtime facade reference does not match the current assembly");
            }

            resolved = current;
            return true;
        }
    }

    private static SandboxRuntimeException Invalid(string message)
        => new(new SandboxError(SandboxErrorCode.ValidationError, message));
}
