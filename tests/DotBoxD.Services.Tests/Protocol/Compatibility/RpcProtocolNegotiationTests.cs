using System.Buffers.Binary;
using DotBoxD.Services.Protocol;
using DotBoxD.Services.Transport;
using Xunit;

namespace DotBoxD.Services.Tests.Protocol.Compatibility;

public sealed class RpcProtocolNegotiationTests
{
    [Fact]
    public void Default_offer_matches_golden_bytes()
    {
        const string golden = "44425831010001000100000001000000" +
            "0000000000000000000000000000000000000001" +
            "0000000000000000000000000000000000000000000000000000000000000000";
        Assert.Equal(golden, Convert.ToHexStringLower(RpcProtocolNegotiation.Encode(new RpcProtocolOffer())));
        Assert.Equal(new RpcProtocolOffer(), RpcProtocolNegotiation.Decode(Convert.FromHexString(golden)));
    }

    [Fact]
    public void Previous_unversioned_cancel_frame_remains_byte_compatible()
    {
        // Frozen before the connection preamble was introduced; v1 preserves the frame body ABI.
        byte[] previousReleaseFrame = [9, 0, 0, 0, 42, 0, 0, 0, 4];
        Assert.True(MessageFramer.TryReadFrameHeader(previousReleaseFrame, out var id, out var type));
        Assert.Equal(42, id);
        Assert.Equal(MessageType.Cancel, type);
        using var current = MessageFramer.FrameToPayload(id, type, []);
        Assert.Equal(previousReleaseFrame, current.Memory.ToArray());
        Assert.Throws<InvalidDataException>(() => MessageFramer.ValidateOutgoingFrame(
            RpcProtocolNegotiation.Encode(new RpcProtocolOffer())));
    }

    [Fact]
    public void Negotiation_is_symmetric_and_ignores_optional_unknown_features()
    {
        var older = new RpcProtocolOffer { SupportedFeatures = 1, MaximumFrameSize = 1024 };
        var newer = new RpcProtocolOffer { MaximumVersion = 2, SupportedFeatures = 3, RequiredFeatures = 1 };
        var result = RpcProtocolNegotiation.Negotiate(older, newer);
        Assert.Equal(new RpcProtocolAgreement { Version = 1, CodecId = 1, Features = 1, MaximumFrameSize = 1024 }, result);
        Assert.Equal(result, RpcProtocolNegotiation.Negotiate(newer, older));
        Assert.Throws<InvalidDataException>(() => RpcProtocolNegotiation.Negotiate(older, newer with { RequiredFeatures = 2 }));
    }

    [Fact]
    public void Incompatible_versions_codecs_and_contracts_fail_before_frames()
    {
        var offer = new RpcProtocolOffer();
        Assert.Throws<InvalidDataException>(() => RpcProtocolNegotiation.Negotiate(offer, offer with { MinimumVersion = 2, MaximumVersion = 2 }));
        Assert.Throws<InvalidDataException>(() => RpcProtocolNegotiation.Negotiate(offer, offer with { CodecId = 2 }));
        Assert.Throws<InvalidDataException>(() => RpcProtocolNegotiation.Negotiate(offer, offer with { ContractFingerprint = new string('a', 64) }));
        var fingerprint = offer with { ContractFingerprint = new string('a', 64) };
        Assert.Equal(fingerprint, RpcProtocolNegotiation.Decode(RpcProtocolNegotiation.Encode(fingerprint)));
    }

    [Fact]
    public void Malformed_preambles_fail_closed()
    {
        var bytes = RpcProtocolNegotiation.Encode(new RpcProtocolOffer());
        foreach (var offset in new[] { 0, 4, 10 })
        {
            var invalid = (byte[])bytes.Clone();
            invalid[offset] = 255;
            Assert.Throws<InvalidDataException>(() => RpcProtocolNegotiation.Decode(invalid));
        }
        Assert.Throws<InvalidDataException>(() => RpcProtocolNegotiation.Decode(bytes.AsSpan(1)));
    }

    [Fact]
    public void Invalid_local_offers_are_argument_errors()
    {
        var valid = new RpcProtocolOffer();
        RpcProtocolOffer[] invalid =
        [
            valid with { MinimumVersion = 0 },
            valid with { MinimumVersion = 2 },
            valid with { CodecId = 0 },
            valid with { RequiredFeatures = 1 },
            valid with { MaximumFrameSize = MessageFramer.HeaderSize - 1 },
            valid with { MaximumFrameSize = MessageFramer.MaxMessageSize + 1 },
            valid with { ContractFingerprint = "abc" },
            valid with { ContractFingerprint = new string('0', 64) },
        ];
        Assert.All(invalid, offer =>
        {
            Assert.Throws<ArgumentException>(() => RpcProtocolNegotiation.Encode(offer));
            Assert.Throws<ArgumentException>(() => RpcProtocolNegotiation.Negotiate(offer, valid));
        });
        Assert.Throws<InvalidDataException>(() => RpcProtocolNegotiation.Negotiate(valid, valid with { CodecId = 0 }));
    }

    [Fact]
    public void Remote_with_a_larger_frame_limit_is_negotiated_down()
    {
        // A later release may raise MaxMessageSize; its default offer must still reach this one.
        var bytes = RpcProtocolNegotiation.Encode(new RpcProtocolOffer());
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(32), 2 * MessageFramer.MaxMessageSize);
        var agreement = RpcProtocolNegotiation.Negotiate(new RpcProtocolOffer(), RpcProtocolNegotiation.Decode(bytes));
        Assert.Equal(MessageFramer.MaxMessageSize, agreement.MaximumFrameSize);
    }

    [Fact]
    public async Task Public_exchange_and_handwritten_exchange_produce_identical_channels()
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        await using var pipes = await DuplexPipePair.ConnectAsync(deadline.Token);
        var (server, client) = (pipes.Server, pipes.Client);
        var offer = new RpcProtocolOffer { MaximumFrameSize = 1024 };
        var automated = RpcProtocolNegotiation.ExchangeAsync(server, offer, ct: deadline.Token);
        await client.WriteAsync(RpcProtocolNegotiation.Encode(offer), deadline.Token);
        var bytes = new byte[RpcProtocolNegotiation.PreambleSize];
        await client.ReadExactlyAsync(bytes, deadline.Token);
        var handwritten = RpcProtocolNegotiation.Negotiate(offer, RpcProtocolNegotiation.Decode(bytes));
        Assert.Equal(handwritten, await automated);
        await using var sender = new StreamConnection(client, ownsStream: false, maxMessageSize: handwritten.MaximumFrameSize);
        await using var receiver = new StreamConnection(server, ownsStream: false, maxMessageSize: handwritten.MaximumFrameSize);
        using var frame = MessageFramer.FrameToPayload(1, MessageType.Cancel, []);
        var receiving = receiver.ReceiveAsync(deadline.Token);
        await sender.SendAsync(frame.Memory, deadline.Token);
        using var received = await receiving;
        Assert.Equal(frame.Memory.ToArray(), received.Memory.ToArray());
    }

    [Fact]
    public async Task Truncated_exchange_is_rejected()
    {
        using var stream = new MemoryStream();
        await Assert.ThrowsAsync<EndOfStreamException>(() => RpcProtocolNegotiation.ExchangeAsync(stream, new RpcProtocolOffer()));
    }

    [Fact]
    public async Task Silent_remote_times_out_and_caller_cancellation_stays_distinct()
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        await using var pipes = await DuplexPipePair.ConnectAsync(deadline.Token);
        await Assert.ThrowsAsync<TimeoutException>(() => RpcProtocolNegotiation.ExchangeAsync(
            pipes.Client, new RpcProtocolOffer(), TimeSpan.FromMilliseconds(50), deadline.Token));

        using var caller = new CancellationTokenSource();
        var exchange = RpcProtocolNegotiation.ExchangeAsync(
            pipes.Client, new RpcProtocolOffer(), ct: caller.Token);
        await caller.CancelAsync();
        var canceled = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => exchange);
        Assert.Equal(caller.Token, canceled.CancellationToken);
    }

    [Fact]
    public async Task Exchange_observes_cancellation_triggered_by_a_successful_stream_write()
    {
        using var caller = new CancellationTokenSource();
        await using var stream = new CancelOnWriteStream(
            RpcProtocolNegotiation.Encode(new RpcProtocolOffer()), caller);

        var canceled = await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            RpcProtocolNegotiation.ExchangeAsync(stream, new RpcProtocolOffer(), ct: caller.Token));

        Assert.Equal(caller.Token, canceled.CancellationToken);
    }

    [Fact]
    public async Task Exchange_leaves_a_frame_sent_right_after_the_preamble_on_the_stream()
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        await using var pipes = await DuplexPipePair.ConnectAsync(deadline.Token);
        using var frame = MessageFramer.FrameToPayload(1, MessageType.Cancel, []);
        byte[] both = [.. RpcProtocolNegotiation.Encode(new RpcProtocolOffer()), .. frame.Memory.Span];
        var sending = pipes.Client.WriteAsync(both, deadline.Token);
        await RpcProtocolNegotiation.ExchangeAsync(pipes.Server, new RpcProtocolOffer(), ct: deadline.Token);
        await sending;
        await pipes.Client.ReadExactlyAsync(new byte[RpcProtocolNegotiation.PreambleSize], deadline.Token);
        await using var receiver = new StreamConnection(pipes.Server, ownsStream: false);
        using var received = await receiver.ReceiveAsync(deadline.Token);
        Assert.Equal(frame.Memory.ToArray(), received.Memory.ToArray());
    }

    [Fact]
    public async Task Short_legacy_frame_is_rejected_although_the_remote_never_reads()
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        using var frame = MessageFramer.FrameToPayload(1, MessageType.Cancel, []);
        await using var stream = new UnreadStream(frame.Memory.ToArray());
        await Assert.ThrowsAsync<InvalidDataException>(() => RpcProtocolNegotiation.ExchangeAsync(
            stream, new RpcProtocolOffer(), TimeSpan.FromMinutes(5), deadline.Token));
    }

    /// <summary>A remote that sent <paramref name="incoming"/>, stays connected and never reads.</summary>
    private sealed class UnreadStream(byte[] incoming) : MemoryStream(incoming)
    {
        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            if (Position == Length)
            {
                await Task.Delay(Timeout.Infinite, cancellationToken);
            }

            return Read(buffer.Span);
        }

        public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
            => new(Task.Delay(Timeout.Infinite, cancellationToken));
    }

    private sealed class CancelOnWriteStream : MemoryStream
    {
        private readonly CancellationTokenSource _caller;

        public CancelOnWriteStream(byte[] incoming, CancellationTokenSource caller)
        {
            Write(incoming);
            Position = 0;
            _caller = caller;
        }

        public override async ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
        {
            await base.WriteAsync(buffer, CancellationToken.None).ConfigureAwait(false);
            _caller.Cancel();
        }

        public override Task FlushAsync(CancellationToken cancellationToken)
            => Task.CompletedTask;
    }
}
