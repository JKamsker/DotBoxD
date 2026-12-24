using System.Collections.Concurrent;
using DotBoxD.Capabilities;
using DotBoxD.Services.Diagnostics;
using DotBoxD.Services.Protocol;
using DotBoxD.Services.Server;

namespace DotBoxD.Services.Peer;

/// <summary>
/// Per-peer inbound capability authorization. Root calls authorize resource = service name. A nested
/// handle authorizes the stable resource <c>{parent resource}/{nested service name}</c> recorded when
/// this peer created it, so grants can scope handles without knowing their random instance ids.
/// </summary>
internal sealed class RpcCapabilityAuthorization
{
    private const int HandlePruneThreshold = 4096;
    private readonly ICapabilityAuditSink? _audit;
    private readonly CapabilitySession? _session;
    private readonly CapabilityPolicy? _policy;
    private readonly Func<string, string, string?, string?>? _resolver;
    private readonly Func<CapabilitySession, string, string, string?, CapabilityDecision>? _authorizer;
    private readonly ConcurrentDictionary<(string Service, string Id), string> _handleResources = new();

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
        => Authorize(request, dispatcher, ResolveResource(request)) is not null;

    /// <summary>
    /// Authorizes a request and returns the registry its handler must use, or <see langword="null"/>
    /// when denied. A grant expiry cancels <paramref name="requestCancellation"/>, which ends the
    /// handler and any response stream it opened.
    /// </summary>
    public IInstanceRegistry? Admit(
        RpcRequest request,
        IServiceDispatcher dispatcher,
        IInstanceRegistry registry,
        CancellationTokenSource? requestCancellation)
    {
        var resource = ResolveResource(request);
        var decision = Authorize(request, dispatcher, resource);
        if (decision is null ||
            (decision.ExpiresAt is { } expiresAt && !RpcGrantExpiry.TrySchedule(expiresAt, requestCancellation)))
        {
            return null;
        }

        return resource is null ? registry : new CapabilityScopedInstanceRegistry(registry, this, resource);
    }

    internal void RecordHandle(IInstanceRegistry registry, string serviceName, string instanceId, string parentResource)
    {
        if (_handleResources.Count >= HandlePruneThreshold)
        {
            foreach (var key in _handleResources.Keys)
            {
                if (!registry.TryGet(key.Service, key.Id, out _))
                {
                    _handleResources.TryRemove(key, out _);
                }
            }
        }

        _handleResources[(serviceName, instanceId)] = parentResource + "/" + serviceName;
    }

    internal void ForgetHandle(string serviceName, string instanceId)
        => _handleResources.TryRemove((serviceName, instanceId), out _);

    private string? ResolveResource(RpcRequest request)
    {
        if (request.InstanceId is not { } instanceId)
        {
            return request.ServiceName;
        }

        return request.ServiceName is { } serviceName &&
            _handleResources.TryGetValue((serviceName, instanceId), out var resource) ? resource : null;
    }

    private CapabilityDecision? Authorize(RpcRequest request, IServiceDispatcher dispatcher, string? resource)
    {
        if (_session is not { } session || session.RevocationToken.IsCancellationRequested)
        {
            return null;
        }

        var started = DateTimeOffset.UtcNow;
        var decision = TryAuthorize(request, dispatcher, session, resource);
        var allowed = !session.RevocationToken.IsCancellationRequested &&
            decision is { Allowed: true } &&
            Equals(decision.Identity, session.Identity) &&
            decision.PolicyVersion == session.PolicyVersion;
        RecordAuditSafely(new CapabilityAuditEvent(
            started,
            Guid.NewGuid(),
            session.Identity,
            session.PolicyVersion,
            "rpc.dispatch",
            dispatcher.ServiceName,
            allowed,
            allowed ? "granted" : "denied",
            Duration: DateTimeOffset.UtcNow - started));
        return allowed ? decision : null;
    }

    private void RecordAuditSafely(CapabilityAuditEvent auditEvent)
    {
        if (_audit is null)
        {
            return;
        }

        try
        {
            _audit.Record(auditEvent);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            // A sink failure must not change the authorization or dispatch result, but it must be visible.
            RpcDiagnostics.Report("Capability audit sink failed", ex);
        }
    }

    private CapabilityDecision? TryAuthorize(
        RpcRequest request,
        IServiceDispatcher dispatcher,
        CapabilitySession session,
        string? resource)
    {
        try
        {
            var additional = _authorizer?.Invoke(session, request.ServiceName, request.MethodName, request.InstanceId);
            if (_policy is null)
            {
                return additional;
            }

            if (additional is not null && !Matches(additional, session))
            {
                return null;
            }

            var decision = AuthorizeWithPolicy(_policy, request, dispatcher, session, resource);
            return additional is null
                ? decision
                : decision with { ExpiresAt = Earliest(decision.ExpiresAt, additional.ExpiresAt) };
        }
        catch
        {
            return null;
        }
    }

    private static bool Matches(CapabilityDecision decision, CapabilitySession session)
        => decision.Allowed && decision.Identity == session.Identity && decision.PolicyVersion == session.PolicyVersion;

    private CapabilityDecision AuthorizeWithPolicy(
        CapabilityPolicy policy,
        RpcRequest request,
        IServiceDispatcher dispatcher,
        CapabilitySession session,
        string? resource)
    {
        var capabilityId = ResolveCapability(request, dispatcher);
        return capabilityId is null || resource is null
            ? CapabilityDecision.Denied(session, "RPC capability metadata or handle scope is missing")
            : CapabilityAuthorizer.Authorize(policy, session, capabilityId, resource, request.MethodName, DateTimeOffset.UtcNow);
    }

    private static DateTimeOffset? Earliest(DateTimeOffset? left, DateTimeOffset? right)
        => left is null ? right : right is null || left < right ? left : right;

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
