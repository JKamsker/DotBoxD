using DotBoxD.Capabilities;

namespace DotBoxD.Services.Transport;

/// <summary>
/// A channel that was authenticated for one host-owned capability session, such as the private pipes
/// of an isolated worker. <see cref="Peer.RpcPeer.Over"/> rejects peer options whose
/// <see cref="Peer.RpcPeerOptions.InboundCapabilitySession"/> differs from this session, so a channel
/// authenticated for one plugin cannot be paired with authorization built for another. Options that configure a
/// capability policy, resolver or authorizer without a session use this session. Authentication alone does not
/// authorize calls: without such configuration every service provided on the peer is callable by the worker, so
/// those services must check the caller themselves.
/// </summary>
public interface IAuthenticatedRpcChannel : IRpcChannel
{
    /// <summary>The session this channel was authenticated for, or null when it carries none.</summary>
    CapabilitySession? AuthenticatedSession { get; }
}
