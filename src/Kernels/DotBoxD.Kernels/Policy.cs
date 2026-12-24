using DotBoxD.Kernels.Model;
using DotBoxD.Kernels.Policies;
using DotBoxD.Kernels.Sandbox;
using DotBoxD.Capabilities;

namespace DotBoxD.Kernels;

using System.Collections.Frozen;
public sealed record CapabilityGrant(
    string Id,
    IReadOnlyDictionary<string, string> Parameters,
    DateTimeOffset? ExpiresAt = null,
    string GrantedBy = "host-policy",
    string Reason = "")
{
    private readonly IReadOnlyDictionary<string, string> _parameters = SnapshotParameters(Parameters);

    public IReadOnlyDictionary<string, string> Parameters
    {
        get => _parameters;
        init => _parameters = SnapshotParameters(value);
    }

    private static IReadOnlyDictionary<string, string> SnapshotParameters(IReadOnlyDictionary<string, string> parameters)
    {
        ArgumentNullException.ThrowIfNull(parameters);
        return ModelCopy.StringDictionary(parameters);
    }
}

public sealed record SandboxPolicy(
    string PolicyId,
    SandboxEffect AllowedEffects,
    IReadOnlyList<CapabilityGrant> Grants,
    ResourceLimits ResourceLimits,
    bool Deterministic = false,
    DateTimeOffset? LogicalNow = null,
    ulong? RandomSeed = null,
    IReadOnlySet<string>? DeclaredOpaqueIdTypes = null,
    PluginIdentity? PluginIdentity = null,
    long PolicyVersion = 1)
{
    internal const string OpaqueIdTypeNameValidationMessage =
        "An opaque-id type name must be a well-formed brand identifier that is not a built-in scalar.";

    private readonly string _policyId = PolicyId;
    private readonly SandboxEffect _allowedEffects = AllowedEffects;
    private IReadOnlyList<CapabilityGrant> _grants = ModelCopy.List(Grants);
    private readonly ResourceLimits _resourceLimits = ResourceLimits;
    private readonly bool _deterministic = Deterministic;
    private readonly DateTimeOffset? _logicalNow = LogicalNow;
    private readonly ulong? _randomSeed = RandomSeed;
    private IReadOnlySet<string> _declaredOpaqueIdTypes = NormalizeOpaqueIdTypes(DeclaredOpaqueIdTypes);
    private readonly DotBoxD.Capabilities.PluginIdentity? _pluginIdentity = PluginIdentity;
    private readonly long _policyVersion = ValidatePolicyVersion(PolicyVersion);
    private DotBoxD.Capabilities.CapabilityPolicy? _capabilityPolicy;

    // Lazily computed and cached so the canonical hash is built at most once per distinct
    // policy instance. Every hash-relevant property resets this so `with` copies recompute,
    // preserving the original recompute-on-change semantics while removing redundant work.
    private Lazy<string>? _hash;

    // Immutable capability index built at most once per distinct policy instance and
    // shared across the lifetime of the run. Keyed by capability id so each lookup is
    // a single O(1) probe plus an O(candidates) active-grant check (typically one
    // candidate) instead of an O(grant-count) scan. Reset when the grant list changes.
    private Lazy<Dictionary<string, CapabilityGrant[]>>? _grantIndex;

    // Wildcard grants (id "*" or "....*"), scanned only after an exact-id miss so the common exact
    // path is unchanged. Built at most once per distinct policy; reset when the grant list changes.
    private Lazy<CapabilityGrant[]>? _wildcardGrants;

    // 0 = not yet computed, 1 = no grant has an expiry, 2 = some grant does. Reset when the grant list changes.
    private int _grantExpiry;

    public string PolicyId { get => _policyId; init { _policyId = value; ResetHash(); } }

    public SandboxEffect AllowedEffects { get => _allowedEffects; init { _allowedEffects = value; ResetHash(); } }

    public IReadOnlyList<CapabilityGrant> Grants
    {
        get => _grants;
        init { _grants = ModelCopy.List(value); _grantIndex = null; _wildcardGrants = null; _grantExpiry = 0; ResetHash(); }
    }

    public ResourceLimits ResourceLimits { get => _resourceLimits; init { _resourceLimits = value; ResetHash(); } }

    public bool Deterministic { get => _deterministic; init { _deterministic = value; ResetHash(); } }

    public DateTimeOffset? LogicalNow { get => _logicalNow; init { _logicalNow = value; ResetHash(); } }

    public ulong? RandomSeed { get => _randomSeed; init { _randomSeed = value; ResetHash(); } }

    /// <summary>
    /// Host-declared opaque-id brand type names this policy permits a module to use, in
    /// type or literal position. Empty by default (fail-closed): a module that references
    /// an opaque-id brand the host did not declare fails validation with E-POLICY-OPAQUE-ID.
    /// </summary>
    public IReadOnlySet<string> DeclaredOpaqueIdTypes
    {
        get => _declaredOpaqueIdTypes;
        init { _declaredOpaqueIdTypes = NormalizeOpaqueIdTypes(value); ResetHash(); }
    }

    /// <summary>Host-authenticated plugin identity associated with this policy, when it is plugin-scoped.</summary>
    public DotBoxD.Capabilities.PluginIdentity? PluginIdentity
    {
        get => _pluginIdentity;
        init { _pluginIdentity = value; ResetHash(); }
    }

    /// <summary>Monotonic host policy version used to reject stale sessions.</summary>
    public long PolicyVersion
    {
        get => _policyVersion;
        init { _policyVersion = ValidatePolicyVersion(value); ResetHash(); }
    }

    /// <summary>Optional shared host capability policy used to authorize IR resource access.</summary>
    public DotBoxD.Capabilities.CapabilityPolicy? CapabilityPolicy
    {
        get => _capabilityPolicy;
        init { _capabilityPolicy = value; ResetHash(); }
    }

    public string Hash => (_hash ??= CreateHashCache()).Value;

    private static IReadOnlySet<string> NormalizeOpaqueIdTypes(IReadOnlySet<string>? declared)
    {
        if (declared is null || declared.Count == 0)
        {
            return EmptyOpaqueIdTypes;
        }

        foreach (var name in declared)
        {
            if (!SandboxType.IsWellFormedOpaqueIdName(name))
            {
                throw new ArgumentException(
                    OpaqueIdTypeNameValidationMessage,
                    nameof(SandboxPolicy.DeclaredOpaqueIdTypes));
            }
        }

        return declared.ToFrozenSet(StringComparer.Ordinal);
    }

    private static readonly IReadOnlySet<string> EmptyOpaqueIdTypes =
        Array.Empty<string>().ToFrozenSet(StringComparer.Ordinal);

    // Shared permissions expire on the host even when a deterministic run freezes logical time.
    internal static DateTimeOffset HostGrantClock => DateTimeOffset.UtcNow;

    public DateTimeOffset GrantClock
        => Deterministic && LogicalNow is not null ? LogicalNow.Value : HostGrantClock;

    // Binding calls check grants against this: GrantClock, or a fixed value when no grant has an expiry (checks then
    // cannot depend on the time, so a call skips reading the clock). A racy first computation is idempotent.
    internal DateTimeOffset BindingGrantClock
        => HasExpiringGrants ? GrantClock : DateTimeOffset.MinValue;

    internal bool HasExpiringGrants
        => (_grantExpiry != 0 ? _grantExpiry : _grantExpiry = _grants.Any(g => g?.ExpiresAt is not null) ? 2 : 1) == 2;

    public bool GrantsCapability(string capabilityId)
    {
        return TryGetActiveGrant(capabilityId, GrantClock, out _);
    }

    // Membership check against an explicit validation-pass clock. Lets a single
    // validation pass capture GrantClock once (which is DateTimeOffset.UtcNow for
    // nondeterministic policies) and reuse it for every capability probe instead of
    // re-reading the wall clock per capability, keeping the pass internally consistent.
    public bool GrantsCapability(string capabilityId, DateTimeOffset now)
    {
        return TryGetActiveGrant(capabilityId, now, out _);
    }

    public CapabilityGrant GetGrant(string capabilityId)
    {
        return TryGetActiveGrant(capabilityId, GrantClock, out var grant)
            ? grant
            : throw new SandboxRuntimeException(new SandboxError(
                SandboxErrorCode.PermissionDenied,
                $"capability {capabilityId} is not granted"));
    }

    public bool TryGetGrant(string capabilityId, out CapabilityGrant grant)
        => TryGetActiveGrant(capabilityId, GrantClock, out grant);

    internal bool TryGetGrant(string capabilityId, DateTimeOffset now, out CapabilityGrant grant)
        => TryGetActiveGrant(capabilityId, now, out grant);

    // Single O(1) indexed lookup by capability id, then a per-id active-grant check
    // (typically one candidate). Expiry is evaluated against the supplied clock so the
    // runtime path keeps its original call-time semantics (passing live GrantClock),
    // while a validation pass can pass one captured clock for every probe. The first
    // matching grant in original list order is returned to preserve FirstOrDefault order.
    private bool TryGetActiveGrant(string capabilityId, DateTimeOffset now, out CapabilityGrant grant)
    {
        ArgumentNullException.ThrowIfNull(capabilityId);

        var index = (_grantIndex ??= CreateGrantIndexCache()).Value;
        if (index.TryGetValue(capabilityId, out var candidates))
        {
            for (var i = 0; i < candidates.Length; i++)
            {
                var candidate = candidates[i];
                if (candidate.ExpiresAt is null || candidate.ExpiresAt > now)
                {
                    grant = candidate;
                    return true;
                }
            }
        }

        // Exact miss: fall back to wildcard grants (e.g. "game.world.monster.*" authorizes the
        // concrete "game.world.monster.health.get"). First active match in original order wins.
        var wildcards = (_wildcardGrants ??= CreateWildcardGrantsCache()).Value;
        for (var i = 0; i < wildcards.Length; i++)
        {
            var candidate = wildcards[i];
            if ((candidate.ExpiresAt is null || candidate.ExpiresAt > now) &&
                CapabilityPattern.Matches(candidate.Id, capabilityId))
            {
                grant = candidate;
                return true;
            }
        }

        grant = null!;
        return false;
    }

    private Lazy<CapabilityGrant[]> CreateWildcardGrantsCache()
        => new(() => BuildWildcardGrants(_grants), LazyThreadSafetyMode.ExecutionAndPublication);

    private static CapabilityGrant[] BuildWildcardGrants(IReadOnlyList<CapabilityGrant> grants)
    {
        var wildcards = new List<CapabilityGrant>();
        for (var i = 0; i < grants.Count; i++)
        {
            var grant = grants[i];
            if (grant is not null &&
                grant.Id is not null &&
                CapabilityPattern.IsWildcard(grant.Id))
            {
                wildcards.Add(grant);
            }
        }

        return wildcards.ToArray();
    }

    private Lazy<Dictionary<string, CapabilityGrant[]>> CreateGrantIndexCache()
        => new(() => BuildGrantIndex(_grants), LazyThreadSafetyMode.ExecutionAndPublication);

    private static Dictionary<string, CapabilityGrant[]> BuildGrantIndex(IReadOnlyList<CapabilityGrant> grants)
    {
        var buckets = new Dictionary<string, List<CapabilityGrant>>(StringComparer.Ordinal);
        for (var i = 0; i < grants.Count; i++)
        {
            var grant = grants[i];
            if (grant is null || grant.Id is null)
            {
                continue;
            }

            if (!buckets.TryGetValue(grant.Id, out var bucket))
            {
                bucket = [];
                buckets.Add(grant.Id, bucket);
            }

            bucket.Add(grant);
        }

        var index = new Dictionary<string, CapabilityGrant[]>(buckets.Count, StringComparer.Ordinal);
        foreach (var (id, bucket) in buckets)
        {
            index.Add(id, bucket.ToArray());
        }

        return index;
    }

    private void ResetHash() => _hash = null;

    private static long ValidatePolicyVersion(long version)
        => version > 0 ? version : throw new ArgumentOutOfRangeException(nameof(PolicyVersion));

    private Lazy<string> CreateHashCache()
        => new(() => PolicyHash.Compute(this), LazyThreadSafetyMode.ExecutionAndPublication);
}
