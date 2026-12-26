using DotBoxD.Codecs.MessagePack;
using DotBoxD.Services.Diagnostics;
using DotBoxD.Services.Exceptions;
using DotBoxD.Services.Generated;
using DotBoxD.Services.Peer;
using DotBoxD.Services.Transport;

namespace DotBoxD.Services.Tests.GeneratedFixtures.Compatibility;

/// <summary>
/// Both ends of the wire compatibility tests. This source is compiled twice: here against current code,
/// and in DotBoxD.Services.Tests.PreviousRelease against the last published packages. Entry points use only
/// framework types, so a test can call the copy in another AssemblyLoadContext.
/// </summary>
public static class WirePeer
{
    /// <summary>Serves <see cref="IWirePeerService"/> until <paramref name="ct"/> is cancelled.</summary>
    public static async Task ServeAsync(Stream stream, CancellationToken ct)
    {
        var channel = new StreamConnection(stream, ownsStream: false);
        var options = new RpcPeerOptions
        {
            // The state query has to run while the cancellation call is still waiting.
            MaxConcurrentInboundDispatch = 4,
            ExceptionTransformer = static ex => RpcErrorInfo.FromException(ex),
        };
        await using var peer = RpcPeer.Over(channel, new MessagePackRpcSerializer(), options)
            .ProvideWirePeerService(new WirePeerService())
            .Start();
        try
        {
            await Task.Delay(Timeout.Infinite, ct).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            // The test is done with this side.
        }
    }

    /// <summary>Calls every member of the remote service and returns what came back, one line per call.</summary>
    public static async Task<string[]> CallAsync(Stream stream, CancellationToken ct)
    {
        var channel = new StreamConnection(stream, ownsStream: false);
        await using var peer = RpcPeer.Over(channel, new MessagePackRpcSerializer()).Start();
        var lines = new List<string>();
        try
        {
            await CallAllAsync(peer.Get<IWirePeerService>(), lines, ct).ConfigureAwait(false);
        }
        catch (OperationCanceledException exception)
        {
            throw new TimeoutException($"No progress after '{lines.LastOrDefault()}'.", exception);
        }

        return [.. lines];
    }

    private static async Task CallAllAsync(IWirePeerService service, List<string> lines, CancellationToken ct)
    {
        var echo = await service.EchoAsync(
            new WirePeerValue { Number = -7, Text = "h\u00e9llo", Data = [0, 127, 255] }, ct).ConfigureAwait(false);
        lines.Add($"echo {echo.Number} {echo.Text} {Convert.ToHexString(echo.Data)}");

        var large = await service.EchoAsync(new WirePeerValue { Data = new byte[200_000] }, ct).ConfigureAwait(false);
        lines.Add($"large {large.Data.Length} {large.Text ?? "null"}");

        var failure = await CatchAsync(() => service.FailAsync("denied", ct)).ConfigureAwait(false);
        lines.Add($"error {failure.Message}");

        lines.Add($"cancel {await CancelOneCallAsync(service, ct).ConfigureAwait(false)}");
        var download = await ReadAsync(service.CountAsync(300, ct)).ConfigureAwait(false);
        lines.Add($"download {download.Count} in order: {download.SequenceEqual(Enumerable.Range(0, 300))}");

        var received = new List<int>();
        var streamFailure = await CatchAsync(() => ReadAsync(service.CountThenFailAsync(3, ct), received)).ConfigureAwait(false);
        lines.Add($"stream-error {string.Join(',', received)} {streamFailure.Message}");

        await foreach (var value in service.CountForeverAsync(ct).ConfigureAwait(false))
        {
            // Leaving early sends a stream cancel frame.
            lines.Add($"stream-cancel {value}");
            break;
        }

        await WaitForStateAsync(service, nameof(service.CountForeverAsync), "stopped", ct).ConfigureAwait(false);

        lines.Add($"upload {await service.SumAsync(WirePeerService.Range(300), ct).ConfigureAwait(false)}");

        await CatchAsync(() => service.SumAsync(new WirePeerService().CountThenFailAsync(3, ct), ct)).ConfigureAwait(false);
        await WaitForStateAsync(service, nameof(service.SumAsync), "failed", ct).ConfigureAwait(false);
        lines.Add("upload-error");

        var source = new WirePeerService();
        var first = await service.TakeFirstAsync(source.CountForeverAsync(ct), ct).ConfigureAwait(false);
        await WaitForStateAsync(source, nameof(source.CountForeverAsync), "stopped", ct).ConfigureAwait(false);
        lines.Add($"upload-cancel {first}");

        var session = await service.OpenSessionAsync("s1", ct).ConfigureAwait(false);
        lines.Add($"instance {await session.GetNameAsync(ct).ConfigureAwait(false)}");
    }

    private static async Task<string> CancelOneCallAsync(IWirePeerService service, CancellationToken ct)
    {
        using var call = CancellationTokenSource.CreateLinkedTokenSource(ct);
        var waiting = service.WaitUntilCanceledAsync(call.Token);
        await WaitForStateAsync(service, nameof(service.WaitUntilCanceledAsync), "waiting", ct).ConfigureAwait(false);
        await call.CancelAsync().ConfigureAwait(false);
        var failure = await CatchAsync(() => waiting).ConfigureAwait(false);
        await WaitForStateAsync(service, nameof(service.WaitUntilCanceledAsync), "canceled", ct).ConfigureAwait(false);
        return failure is OperationCanceledException ? "observed by both sides" : failure.ToString();
    }

    private static async Task WaitForStateAsync(
        IWirePeerService service, string method, string state, CancellationToken ct)
    {
        while (await service.GetStateAsync(method, ct).ConfigureAwait(false) != state)
        {
            await Task.Delay(10, ct).ConfigureAwait(false);
        }
    }

    private static async Task<List<int>> ReadAsync(IAsyncEnumerable<int> values, List<int>? into = null)
    {
        into ??= [];
        await foreach (var value in values.ConfigureAwait(false))
        {
            into.Add(value);
        }

        return into;
    }

    private static async Task<Exception> CatchAsync(Func<Task> action)
    {
        try
        {
            await action().ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is ServiceException or OperationCanceledException or InvalidOperationException)
        {
            return ex;
        }

        throw new InvalidOperationException("The call was expected to fail.");
    }
}
