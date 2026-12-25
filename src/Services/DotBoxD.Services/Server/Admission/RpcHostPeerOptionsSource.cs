using DotBoxD.Services.Peer;
using DotBoxD.Services.Serialization;
using DotBoxD.Services.Transport;

namespace DotBoxD.Services.Server;

/// <summary>
/// Supplies the options for each accepted peer: one shared options instance, or a host factory that
/// runs per connection, for example to authenticate the connection and bind its own capability session.
/// </summary>
internal sealed class RpcHostPeerOptionsSource
{
    private readonly RpcPeerOptions _shared;
    private readonly Func<IRpcChannel, CancellationToken, ValueTask<RpcPeerOptions>>? _factory;

    private RpcHostPeerOptionsSource(
        RpcPeerOptions shared,
        Func<IRpcChannel, CancellationToken, ValueTask<RpcPeerOptions>>? factory)
    {
        _shared = shared;
        _factory = factory;
    }

    public RpcPeerOptions HostOptions => _shared;

    public static RpcHostPeerOptionsSource Shared(RpcPeerOptions options, ISerializer serializer, string paramName)
    {
        RejectCapabilityState(options, paramName);
        // Every connection uses these options, so a serializer that cannot enforce them fails Listen, not each accept.
        options.ValidateSerializer(serializer, paramName);
        return new RpcHostPeerOptionsSource(options, factory: null);
    }

    public static RpcHostPeerOptionsSource PerConnection(
        RpcPeerOptions hostOptions,
        Func<IRpcChannel, CancellationToken, ValueTask<RpcPeerOptions>> factory,
        string paramName)
    {
        RejectCapabilityState(hostOptions, paramName);
        return new RpcHostPeerOptionsSource(hostOptions, factory);
    }

    public async ValueTask<RpcPeerOptions> CreateAsync(IRpcChannel connection, CancellationToken ct)
    {
        if (_factory is null)
        {
            return _shared;
        }

        ct.ThrowIfCancellationRequested();
        var options = await _factory(connection, ct).ConfigureAwait(false);
        ct.ThrowIfCancellationRequested();
        return options ??
            throw new InvalidOperationException("The per-connection peer options factory returned null.");
    }

    // A capability session or policy identifies one authenticated party. Sharing it through static
    // listener options would grant every connecting process the same identity and grants.
    private static void RejectCapabilityState(RpcPeerOptions options, string paramName)
    {
        if (options.InboundCapabilitySession is not null || options.InboundCapabilityPolicy is not null)
        {
            throw new ArgumentException(
                "Listener options must not carry an inbound capability session or policy, because every accepted " +
                "connection would share them. Use the per-connection peer options factory overload of RpcHost.Listen.",
                paramName);
        }
    }
}
