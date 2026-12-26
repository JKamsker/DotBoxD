using System.Reflection;
using DotBoxD.Services.Peer;
using DotBoxD.Services.Protocol;
using DotBoxD.Services.Tests.GeneratedFixtures.Compatibility;
using Xunit;

namespace DotBoxD.Services.Tests.Protocol.Compatibility;

/// <summary>Live calls between current code (N) and the last published packages (N-1).</summary>
public sealed class PreviousReleasePeerTests
{
    private static readonly string[] s_expected =
    [
        "echo -7 h\u00e9llo 007FFF",
        "large 200000 null",
        "error denied",
        "cancel observed by both sides",
        "download 300 in order: True",
        "stream-error 0,1,2 stream failed",
        "stream-cancel 0",
        "upload 44850",
        "upload-error",
        "upload-cancel 0",
        "instance s1",
    ];

    [Fact]
    public void Previous_peer_runs_the_published_assembly()
    {
        var current = typeof(RpcPeer).Assembly;
        var previous = PreviousReleasePeer.ServicesAssembly;
        Assert.NotSame(current, previous);
        Assert.NotEqual(current.ManifestModule.ModuleVersionId, previous.ManifestModule.ModuleVersionId);
        var version = previous.GetCustomAttribute<AssemblyInformationalVersionAttribute>()!.InformationalVersion;
        Assert.Equal(PreviousReleasePeer.PinnedVersion, version.Split('+')[0]);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public async Task Peers_complete_every_kind_of_call(bool previousServer, bool previousClient)
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        await using var pipes = await DuplexPipePair.ConnectAsync(deadline.Token);
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(deadline.Token);
        Task serving = previousServer
            ? PreviousReleasePeer.ServeAsync(pipes.Server, stop.Token)
            : WirePeer.ServeAsync(pipes.Server, stop.Token);
        var calling = previousClient
            ? PreviousReleasePeer.CallAsync(pipes.Client, deadline.Token)
            : WirePeer.CallAsync(pipes.Client, deadline.Token);
        if (await Task.WhenAny(serving, calling) == serving)
        {
            await serving;
        }

        var lines = await calling;
        await stop.CancelAsync();
        await serving;
        Assert.Equal(s_expected, lines);
    }

    [Fact]
    public async Task Negotiation_rejects_a_previous_peer_from_its_first_frame()
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        await using var pipes = await DuplexPipePair.ConnectAsync(deadline.Token);
        var calling = PreviousReleasePeer.CallAsync(pipes.Client, deadline.Token);
        await Assert.ThrowsAsync<InvalidDataException>(() => RpcProtocolNegotiation.ExchangeAsync(
            pipes.Server, new RpcProtocolOffer(), TimeSpan.FromMinutes(5), deadline.Token));

        await pipes.Server.DisposeAsync();
        await Assert.ThrowsAnyAsync<Exception>(() => calling);
        Assert.False(deadline.IsCancellationRequested);
    }

    [Fact]
    public async Task Previous_peer_rejects_the_preamble_without_waiting_for_more()
    {
        // Shorter than the 30 second idle timeout a peer applies while it waits for the rest of a frame.
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        await using var pipes = await DuplexPipePair.ConnectAsync(deadline.Token);
        var calling = PreviousReleasePeer.CallAsync(pipes.Client, deadline.Token);
        await pipes.Server.WriteAsync(RpcProtocolNegotiation.Encode(new RpcProtocolOffer()), deadline.Token);

        // The outer type belongs to the previous release; the frame error inside is a framework type.
        var failure = await Assert.ThrowsAnyAsync<Exception>(() => calling);
        Assert.IsType<InvalidDataException>(failure.InnerException);
        Assert.False(deadline.IsCancellationRequested);
    }

    [Fact]
    public async Task Negotiated_connection_carries_the_same_calls()
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        await using var pipes = await DuplexPipePair.ConnectAsync(deadline.Token);
        await Task.WhenAll(
            RpcProtocolNegotiation.ExchangeAsync(pipes.Server, new RpcProtocolOffer(), ct: deadline.Token),
            RpcProtocolNegotiation.ExchangeAsync(pipes.Client, new RpcProtocolOffer(), ct: deadline.Token));
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(deadline.Token);
        // After the preamble a version 1 connection is byte-for-byte the legacy one, so N-1 can take over the stream.
        var serving = PreviousReleasePeer.ServeAsync(pipes.Server, stop.Token);
        Assert.Equal(s_expected, await WirePeer.CallAsync(pipes.Client, deadline.Token));
        await stop.CancelAsync();
        await serving;
    }
}
