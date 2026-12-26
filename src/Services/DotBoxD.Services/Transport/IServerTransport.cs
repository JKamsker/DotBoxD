namespace DotBoxD.Services.Transport;

/// <summary>
/// Represents a server-side transport that accepts incoming connections.
/// </summary>
/// <remarks>
/// If disposal re-enters the owning <c>RpcHost</c>, await that call from the disposal execution
/// context. Do not dispatch it through APIs that suppress <see cref="ExecutionContext"/> flow,
/// because the host cannot distinguish that detached work from an unrelated concurrent disposal.
/// </remarks>
public interface IServerTransport : IAsyncDisposable
{
    /// <summary>
    /// Starts listening for connections.
    /// </summary>
    /// <remarks>
    /// <paramref name="ct"/> belongs to one run of the owning <c>RpcHost</c>. A callback registered on it can
    /// still run after that start failed or the host stopped, so it must only touch state of its own run.
    /// </remarks>
    Task StartAsync(CancellationToken ct = default);

    /// <summary>
    /// Accepts an incoming connection.
    /// </summary>
    Task<IRpcChannel> AcceptAsync(CancellationToken ct = default);

    /// <summary>
    /// Stops listening for connections.
    /// </summary>
    /// <remarks>
    /// The owning <c>RpcHost</c> waits for this call while it stops or is disposed. An implementation must
    /// not wait here for the host's own <c>StopAsync</c> or <c>DisposeAsync</c>, because both would wait
    /// for each other.
    /// </remarks>
    Task StopAsync(CancellationToken ct = default);

}
