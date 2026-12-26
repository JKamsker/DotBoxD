namespace DotBoxD.Hosting;

using DotBoxD.Kernels;

/// <summary>
/// The time in which a run's calls checked their grants: from just before its dispatch until its result is validated.
/// A grant that authorized a call can expire before the run ends, so evidence of that call is checked against every
/// grant the call could have used, not only the one that is still active afterwards.
/// </summary>
internal readonly record struct RunGrantWindow(DateTimeOffset Start, DateTimeOffset End)
{
    public static RunGrantWindow Since(DateTimeOffset start, SandboxPolicy policy)
        => new(start, policy.BindingGrantClock);

    public bool AnyGrantMatches<TState>(
        SandboxPolicy policy,
        string capabilityId,
        TState state,
        Func<CapabilityGrant, TState, bool> matches)
    {
        // A policy resolves a capability to its first active grant, and grants only ever become inactive. The resolved
        // grant therefore changes exactly when it expires.
        var clock = Start;
        while (policy.TryGetGrant(capabilityId, clock, out var grant))
        {
            if (matches(grant, state))
            {
                return true;
            }

            if (grant.ExpiresAt is not { } expiresAt || expiresAt > End)
            {
                return false;
            }

            clock = expiresAt;
        }

        return false;
    }
}
