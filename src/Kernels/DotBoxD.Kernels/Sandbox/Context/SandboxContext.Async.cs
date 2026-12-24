namespace DotBoxD.Kernels.Sandbox;

using DotBoxD.Kernels;

public sealed partial class SandboxContext : IDisposable
{
    private DateTimeOffset? _bindingGrantClock;

    public bool AsyncEnabled => Policy.GrantsCapability(RuntimeCapabilityIds.Async, EffectiveGrantClock);

    /// <summary>
    /// Freezes the grant clock for one binding call. When no grant has an expiry there is nothing to freeze: every
    /// check gives the same answer at any time (see <see cref="SandboxPolicy.BindingGrantClock"/>).
    /// </summary>
    internal BindingGrantClockScope BeginBindingGrantClockScope()
        => Policy.HasExpiringGrants ? BeginBindingGrantClockScope(Policy.GrantClock) : default;

    internal BindingGrantClockScope BeginBindingGrantClockScope(DateTimeOffset now)
    {
        var previous = _bindingGrantClock;
        _bindingGrantClock = now;
        return new BindingGrantClockScope(this, previous);
    }

    private DateTimeOffset EffectiveGrantClock => _bindingGrantClock ?? Policy.BindingGrantClock;

    internal readonly struct BindingGrantClockScope(
        SandboxContext? context,
        DateTimeOffset? previous) : IDisposable
    {
        public void Dispose()
        {
            if (context is not null)
            {
                context._bindingGrantClock = previous;
            }
        }
    }
}
