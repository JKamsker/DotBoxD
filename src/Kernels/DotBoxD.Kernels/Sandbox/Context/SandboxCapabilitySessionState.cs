using System.Runtime.CompilerServices;
using DotBoxD.Capabilities;

namespace DotBoxD.Kernels.Sandbox;

internal static class SandboxCapabilitySessionState
{
    private static readonly ConditionalWeakTable<SandboxContext, CapabilityState> States = new();

    public static CancellationToken Attach(SandboxContext context, CapabilitySession? session, CancellationToken cancellationToken)
    {
        if (session is null)
        {
            return cancellationToken;
        }

        if (session.RevocationToken.CanBeCanceled && session.RevocationToken != cancellationToken)
        {
            var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, session.RevocationToken);
            States.Add(context, new CapabilityState(session, linked));
            return linked.Token;
        }

        States.Add(context, new CapabilityState(session, Cancellation: null));
        return cancellationToken;
    }

    public static CapabilitySession? Get(SandboxContext context) =>
        States.TryGetValue(context, out var state) ? state.Session : null;

    public static void Remove(SandboxContext context)
    {
        if (States.TryGetValue(context, out var state))
        {
            state.Cancellation?.Dispose();
            States.Remove(context);
        }
    }

    private sealed record CapabilityState(CapabilitySession Session, CancellationTokenSource? Cancellation);
}
