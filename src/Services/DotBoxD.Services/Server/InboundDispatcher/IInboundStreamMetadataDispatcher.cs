namespace DotBoxD.Services.Server;

/// <summary>
/// Describes the inbound stream arguments each wire method of a dispatcher accepts, so a peer can reject a request
/// whose declared stream handles do not match — without registering receivers for them — before the request is
/// queued or dispatched. Generated dispatchers for services with streaming members implement it. A hand-written
/// dispatcher can implement it to get the same check; without it (and without
/// <see cref="INonStreamingServiceDispatcher"/>), declared streams are admitted and only checked when the handler
/// claims them.
/// </summary>
public interface IInboundStreamMetadataDispatcher
{
    /// <summary>
    /// Gets how many binary (<see cref="System.IO.Stream"/> or <see cref="System.IO.Pipelines.Pipe"/>) and item
    /// (<see cref="IAsyncEnumerable{T}"/>) stream arguments <paramref name="methodName"/> takes. Returns
    /// <see langword="false"/> when the dispatcher has no such method.
    /// </summary>
    bool TryGetInboundStreamCounts(string methodName, out int binaryStreams, out int itemStreams);
}
