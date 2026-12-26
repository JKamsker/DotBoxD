using System.Security.Cryptography;
using System.Text;
using DotBoxD.Kernels.Bindings;
using DotBoxD.Kernels.Model;
using DotBoxD.Kernels.Validation;

namespace DotBoxD.Hosting.Execution;

internal static class ExecutionPlanBuilder
{
    public static ExecutionPlan Build(
        SandboxModule module,
        SandboxPolicy policy,
        BindingRegistry bindings,
        IReadOnlyDictionary<string, FunctionAnalysis> functions,
        IReadOnlyDictionary<string, IReadOnlySet<string>> bindingReferences,
        byte[] planSigningKey,
        CancellationToken cancellationToken = default)
    {
        var moduleHash = HashModule(module, cancellationToken);
        var planHash = Hash("plan-v1", moduleHash, policy.Hash, bindings.ManifestHash);
        var planSeal = Seal(planSigningKey, moduleHash, planHash, policy, bindings.ManifestHash, functions, bindingReferences, cancellationToken);
        return new ExecutionPlan(
            moduleHash,
            planHash,
            new ExecutionPlanSeal(planSeal),
            policy.Hash,
            bindings.ManifestHash,
            module,
            policy,
            bindings,
            policy.ResourceLimits,
            functions,
            bindingReferences);
    }

    private static string HashModule(SandboxModule module, CancellationToken cancellationToken)
    {
        try
        {
            return CanonicalModuleHasher.Hash(module, cancellationToken);
        }
        catch (InsufficientExecutionStackException)
        {
            throw new SandboxValidationException([ModuleValidator.TooDeep()]);
        }
    }

    private static string Hash(params string[] parts)
        => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join('|', parts)))).ToLowerInvariant();

    private static string Seal(
        byte[] planSigningKey,
        string moduleHash,
        string planHash,
        SandboxPolicy policy,
        string bindingManifestHash,
        IReadOnlyDictionary<string, FunctionAnalysis> functions,
        IReadOnlyDictionary<string, IReadOnlySet<string>> bindingReferences,
        CancellationToken cancellationToken)
    {
        using var hash = IncrementalHash.CreateHMAC(HashAlgorithmName.SHA256, planSigningKey);
        var parts = new SealParts(hash, cancellationToken);
        foreach (var part in new[]
        {
            "plan-seal-v1",
            moduleHash,
            planHash,
            policy.Hash,
            bindingManifestHash,
            policy.ResourceLimits.MaxFuel.ToString(System.Globalization.CultureInfo.InvariantCulture),
            policy.ResourceLimits.MaxAllocatedBytes.ToString(System.Globalization.CultureInfo.InvariantCulture),
            policy.ResourceLimits.MaxCallDepth.ToString(System.Globalization.CultureInfo.InvariantCulture),
            policy.ResourceLimits.MaxHostCalls.ToString(System.Globalization.CultureInfo.InvariantCulture),
            policy.ResourceLimits.MaxListLength.ToString(System.Globalization.CultureInfo.InvariantCulture),
            policy.ResourceLimits.MaxMapEntries.ToString(System.Globalization.CultureInfo.InvariantCulture),
            policy.ResourceLimits.MaxCollectionDepth.ToString(System.Globalization.CultureInfo.InvariantCulture),
            policy.ResourceLimits.MaxTotalCollectionElements.ToString(System.Globalization.CultureInfo.InvariantCulture),
            policy.ResourceLimits.MaxFileBytesRead.ToString(System.Globalization.CultureInfo.InvariantCulture),
            policy.ResourceLimits.MaxFileBytesWritten.ToString(System.Globalization.CultureInfo.InvariantCulture),
            policy.ResourceLimits.MaxNetworkBytesRead.ToString(System.Globalization.CultureInfo.InvariantCulture),
            policy.ResourceLimits.MaxNetworkBytesWritten.ToString(System.Globalization.CultureInfo.InvariantCulture),
            policy.ResourceLimits.MaxLogEvents.ToString(System.Globalization.CultureInfo.InvariantCulture),
            policy.ResourceLimits.MaxLogMessageLength.ToString(System.Globalization.CultureInfo.InvariantCulture),
            policy.ResourceLimits.MaxStringLength.ToString(System.Globalization.CultureInfo.InvariantCulture),
            policy.ResourceLimits.MaxTotalStringBytes.ToString(System.Globalization.CultureInfo.InvariantCulture),
            policy.ResourceLimits.MaxWallTime?.Ticks.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? ""
        })
        {
            parts.Add(part);
        }

        foreach (var item in functions.OrderBy(item => item.Key, StringComparer.Ordinal))
        {
            parts.Add(item.Key);
            parts.Add(item.Value.ReturnType.ToString());
            parts.Add(((int)item.Value.Effects).ToString(System.Globalization.CultureInfo.InvariantCulture));
            parts.Add(item.Value.CanReorder.ToString());
        }
        foreach (var item in bindingReferences.OrderBy(item => item.Key, StringComparer.Ordinal))
        {
            parts.Add(item.Key);
            foreach (var bindingId in item.Value.Order(StringComparer.Ordinal))
            {
                parts.Add(bindingId);
            }
        }

        parts.Flush();
        return Convert.ToHexString(hash.GetHashAndReset()).ToLowerInvariant();
    }

    /// <summary>Hashes length-prefixed parts as they are added; all of them together can be very long.</summary>
    private sealed class SealParts(IncrementalHash hash, CancellationToken cancellationToken)
    {
        private const int FlushLength = 16 * 1024;

        private readonly StringBuilder _pending = new();

        public void Add(string part)
        {
            _pending.Append(part.Length).Append(':').Append(part).Append('|');
            if (_pending.Length >= FlushLength)
            {
                Flush();
            }
        }

        public void Flush()
        {
            cancellationToken.ThrowIfCancellationRequested();
            hash.AppendData(Encoding.UTF8.GetBytes(_pending.ToString()));
            _pending.Clear();
        }
    }
}
