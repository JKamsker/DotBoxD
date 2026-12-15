using DotBoxD.Capabilities;
using DotBoxD.Services.Protocol;
using DotBoxD.Services.Server;

namespace DotBoxD.Services.Peer;

internal sealed class RpcCapabilityAuthorization
{
    private readonly ICapabilityAuditSink? _audit;
    private readonly CapabilitySession? _session;
    private readonly CapabilityPolicy? _policy;
    private readonly Func<string, string, string?, string?>? _resolver;
    private readonly Func<CapabilitySession, string, string, string?, CapabilityDecision>? _authorizer;

    public RpcCapabilityAuthorization(
        CapabilitySession? session,
        CapabilityPolicy? policy,
        Func<string, string, string?, string?>? resolver,
        Func<CapabilitySession, string, string, string?, CapabilityDecision>? authorizer,
        ICapabilityAuditSink? audit = null)
    {
        _session = session;
        _audit = audit;
        _policy = policy;
        _resolver = resolver;
        _authorizer = authorizer;
    }

    public bool IsAllowed(RpcRequest request, IServiceDispatcher dispatcher)
    {
        if (_session is not { } session || session.RevocationToken.IsCancellationRequested)
        {
            return false;
        }

        var started = DateTimeOffset.UtcNow;
        var decision = TryAuthorize(request, dispatcher, session);
        var allowed = decision is { Allowed: true } &&
            Equals(decision.Identity, session.Identity) &&
            decision.PolicyVersion == session.PolicyVersion;
        _audit?.Record(new CapabilityAuditEvent(started, Guid.NewGuid(), session.Identity, session.PolicyVersion,
            "rpc.dispatch", dispatcher.ServiceName, allowed, allowed ? "granted" : "denied",
            Duration: DateTimeOffset.UtcNow - started));
        return allowed;
    }

    private CapabilityDecision? TryAuthorize(
        RpcRequest request,
        IServiceDispatcher dispatcher,
        CapabilitySession session)
    {
        try
        {
            if (_authorizer is not null)
            {
                var additional = _authorizer(session, request.ServiceName, request.MethodName, request.InstanceId);
                if (_policy is null || !additional.Allowed || additional.Identity != session.Identity ||
                    additional.PolicyVersion != session.PolicyVersion)
                {
                    return _policy is null ? additional : null;
                }
            }

            if (_policy is null)
            {
                return null;
            }

            var capabilityId = ResolveCapability(request, dispatcher);
            return capabilityId is null
                ? CapabilityDecision.Denied(session, "RPC capability metadata is missing")
                : CapabilityAuthorizer.Authorize(
                    _policy,
                    session,
                    capabilityId,
                    request.InstanceId ?? request.ServiceName,
                    request.MethodName,
                    DateTimeOffset.UtcNow);
        }
        catch
        {
            return null;
        }
    }

    private string? ResolveCapability(RpcRequest request, IServiceDispatcher dispatcher)
    {
        if (_resolver is not null)
        {
            return _resolver(request.ServiceName, request.MethodName, request.InstanceId);
        }

        return dispatcher is ICapabilityMetadataDispatcher generated &&
               generated.TryGetCapabilityId(request.MethodName, out var id) ? id : null;
    }
}
