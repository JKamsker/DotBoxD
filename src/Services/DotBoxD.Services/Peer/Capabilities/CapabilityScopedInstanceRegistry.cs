using DotBoxD.Services.Server;

namespace DotBoxD.Services.Peer;

/// <summary>
/// Per-request view of a peer's instance registry. It records the stable capability resource of
/// each handle that the authorized handler creates.
/// </summary>
internal sealed class CapabilityScopedInstanceRegistry : IInstanceRegistry
{
    private readonly IInstanceRegistry _inner;
    private readonly RpcCapabilityAuthorization _authorization;
    private readonly string _parentResource;

    public CapabilityScopedInstanceRegistry(
        IInstanceRegistry inner,
        RpcCapabilityAuthorization authorization,
        string parentResource)
    {
        _inner = inner;
        _authorization = authorization;
        _parentResource = parentResource;
    }

    public string Register(string serviceName, object instance)
    {
        var id = _inner.Register(serviceName, instance);
        _authorization.RecordHandle(_inner, serviceName, id, _parentResource);
        return id;
    }

    public bool TryGet(string serviceName, string instanceId, out object instance)
        => _inner.TryGet(serviceName, instanceId, out instance);

    public bool TryAcquire(string serviceName, string instanceId, out object instance, out IAsyncDisposable lease)
        => _inner.TryAcquire(serviceName, instanceId, out instance, out lease);

    public void Release(string serviceName, string instanceId)
    {
        _authorization.ForgetHandle(serviceName, instanceId);
        _inner.Release(serviceName, instanceId);
    }

    public ValueTask ReleaseAsync(string serviceName, string instanceId)
    {
        _authorization.ForgetHandle(serviceName, instanceId);
        return _inner.ReleaseAsync(serviceName, instanceId);
    }

    public void ReleaseAll() => _inner.ReleaseAll();
}
