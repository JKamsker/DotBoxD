using System.Buffers;
using DotBoxD.Codecs.MessagePack;
using DotBoxD.Services.Diagnostics;
using DotBoxD.Services.Peer;
using DotBoxD.Services.Protocol;
using DotBoxD.Services.Serialization;
using DotBoxD.Services.Server;
using DotBoxD.Services.Streaming.Core;
using DotBoxD.Services.Tests.GeneratedFixtures;
using DotBoxD.Services.Tests.Streaming.Core;
using Xunit;

namespace DotBoxD.Services.Tests.Streaming.Admission;

/// <summary>
/// A request may only declare the inbound streams its target method takes. Anything else is a protocol error
/// raised before a receiver is registered or credit granted, so streams cannot be parked on non-streaming methods or
/// extra handles of a streaming method. A request whose service does not resolve gets the usual not-found error and
/// its streams are never registered, so it is not a protocol violation.
/// </summary>
public sealed class InboundStreamShapeTests
{
    private static readonly MessagePackRpcSerializer Serializer = new();

    [Fact]
    public async Task Streams_declared_for_an_unknown_service_get_the_not_found_error_without_registering()
    {
        var harness = new Harness(new RpcPeerOptions { MaxInboundStreamBufferedBytes = 64L * 1024 * 1024 });

        var accepted = await harness.AcceptAsync("Missing", "Upload", Binary(1), Items(2));

        await harness.AssertAnsweredWithoutStreamsAsync(accepted, RpcErrorTypes.ServiceNotFound);
    }

    [Fact]
    public async Task Streams_declared_while_inbound_calls_are_rejected_get_the_rejection_without_registering()
    {
        var harness = new Harness(new RpcPeerOptions { RejectInboundCalls = true }, new StreamingSvcDispatcher());

        var accepted = await harness.AcceptAsync("Svc", "Upload", Binary(1));

        await harness.AssertAnsweredWithoutStreamsAsync(accepted, RpcErrorTypes.InboundRejected);
    }

    [Fact]
    public async Task Streams_declared_for_a_non_streaming_service_are_rejected_without_registering()
    {
        var harness = new Harness(dispatcher: new NonStreamingDispatcher());

        var accepted = await harness.AcceptAsync("Plain", "Get", Binary(1));

        harness.AssertRejected(accepted, "does not accept inbound streams");
    }

    [Theory]
    [InlineData("NoSuchMethod", new[] { RpcStreamKind.Binary }, "unknown method")]
    [InlineData(nameof(IGeneratedStreamingService.Numbers), new[] { RpcStreamKind.Binary }, "takes 0 and 0")]
    [InlineData(nameof(IGeneratedStreamingService.UploadBytesAsync), new[] { RpcStreamKind.Items }, "takes 1 and 0")]
    [InlineData(
        nameof(IGeneratedStreamingService.UploadBytesAsync),
        new[] { RpcStreamKind.Binary, RpcStreamKind.Binary },
        "takes 1 and 0")]
    [InlineData(
        nameof(IGeneratedStreamingService.UploadAsync),
        new[] { RpcStreamKind.Binary, RpcStreamKind.Items, RpcStreamKind.Items },
        "takes 1 and 1")]
    public async Task Streams_a_generated_method_does_not_take_are_rejected_without_registering(
        string method,
        RpcStreamKind[] kinds,
        string expectedError)
    {
        var harness = new Harness(dispatcher: new GeneratedStreamingServiceDispatcher());

        var accepted = await harness.AcceptAsync(nameof(IGeneratedStreamingService), method, Handles(kinds));

        harness.AssertRejected(accepted, expectedError);
    }

    [Theory]
    [InlineData(nameof(IGeneratedStreamingService.UploadBytesAsync), new[] { RpcStreamKind.Binary })]
    [InlineData(nameof(IGeneratedStreamingService.UploadAsync), new[] { RpcStreamKind.Items, RpcStreamKind.Binary })]
    public async Task Streams_matching_the_generated_method_are_registered(string method, RpcStreamKind[] kinds)
    {
        var harness = new Harness(dispatcher: new GeneratedStreamingServiceDispatcher());

        var accepted = await harness.AcceptAsync(nameof(IGeneratedStreamingService), method, Handles(kinds));

        Assert.True(accepted);
        Assert.Empty(harness.Errors);
        Assert.Equal(kinds.Length, harness.Streams.InboundReceiverCount);
        harness.Streams.Stop();
    }

    [Fact]
    public async Task A_hand_written_streaming_dispatcher_without_metadata_still_admits_declared_streams()
    {
        var harness = new Harness(dispatcher: new StreamingSvcDispatcher());

        var accepted = await harness.AcceptAsync("Svc", "Anything", Binary(1), Items(2));

        Assert.True(accepted);
        Assert.Empty(harness.Errors);
        Assert.Equal(2, harness.Streams.InboundReceiverCount);
        harness.Streams.Stop();
    }

    [Fact]
    public void Generated_streaming_dispatchers_publish_each_methods_inbound_stream_counts()
    {
        IInboundStreamMetadataDispatcher metadata = new GeneratedStreamingServiceDispatcher();

        Assert.Equal((true, 0, 0), Counts(metadata, nameof(IGeneratedStreamingService.Numbers)));
        Assert.Equal((true, 0, 0), Counts(metadata, nameof(IGeneratedStreamingService.NumbersAsync)));
        Assert.Equal((true, 1, 0), Counts(metadata, nameof(IGeneratedStreamingService.UploadBytesAsync)));
        Assert.Equal((true, 1, 1), Counts(metadata, nameof(IGeneratedStreamingService.UploadAsync)));
        Assert.Equal((true, 1, 1), Counts(metadata, nameof(IGeneratedStreamingService.StreamUploadAsync)));
        Assert.Equal((false, 0, 0), Counts(metadata, "NoSuchMethod"));
    }

    [Fact]
    public void Generated_non_streaming_dispatchers_stay_marked_non_streaming()
    {
        var dispatcher = new DispatchCancellationServiceDispatcher();

        Assert.IsAssignableFrom<INonStreamingServiceDispatcher>(dispatcher);
        Assert.False(typeof(IInboundStreamMetadataDispatcher).IsAssignableFrom(dispatcher.GetType()));
    }

    private static (bool Found, int Binary, int Items) Counts(IInboundStreamMetadataDispatcher metadata, string method)
    {
        var found = metadata.TryGetInboundStreamCounts(method, out var binary, out var items);
        return (found, binary, items);
    }

    private static RpcStreamHandle Binary(int id) => new(id, RpcStreamKind.Binary);

    private static RpcStreamHandle Items(int id) => new(id, RpcStreamKind.Items);

    private static RpcStreamHandle[] Handles(RpcStreamKind[] kinds) =>
        kinds.Select((kind, index) => new RpcStreamHandle(100 + index, kind)).ToArray();

    private sealed class Harness
    {
        private readonly RpcPeerInboundDispatcher _inbound;
        private readonly TaskCompletionSource<byte[]> _error = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private MessageType? _sent;

        public Harness(RpcPeerOptions? options = null, IServiceDispatcher? dispatcher = null)
        {
            Streams = new RpcStreamManager(Serializer, SendAsync, exceptionTransformer: null);
            _inbound = new RpcPeerInboundDispatcher(
                Serializer,
                options ?? new RpcPeerOptions(),
                Streams,
                SendAsync,
                (_, _, message, _) => Errors.Add(message),
                dispatchError: static (_, _) => { });
            if (dispatcher is not null)
            {
                _inbound.AddDispatcher(dispatcher);
            }
        }

        public RpcStreamManager Streams { get; }

        public List<string> Errors { get; } = new();

        public int CreditFrames { get; private set; }

        public async Task<bool> AcceptAsync(string service, string method, params RpcStreamHandle[] streams)
        {
            var frame = MessageFramer.FrameMessage(
                Serializer,
                7,
                MessageType.Request,
                new RpcRequest { MessageId = 7, ServiceName = service, MethodName = method, Streams = streams },
                ReadOnlySpan<byte>.Empty);

            // Like the read loop, hand the frame to the dispatcher once accepted; it disposes it after dispatch.
            var accepted = await _inbound.AcceptRequestAsync(frame, 7, CancellationToken.None);
            if (!accepted)
            {
                frame.Dispose();
            }

            return accepted;
        }

        /// <summary>The request ran the normal dispatch path, answering with <paramref name="errorType"/>.</summary>
        public async Task AssertAnsweredWithoutStreamsAsync(bool accepted, string errorType)
        {
            Assert.True(accepted);
            Assert.Equal(0, Streams.InboundReceiverCount);
            _inbound.Start(CancellationToken.None); // dispatches the queued request
            var frame = await _error.Task.WaitAsync(TimeSpan.FromSeconds(10));
            Assert.True(MessageFramer.TryReadFrame(frame, out _, out _, out var envelope, out _));
            Assert.Equal(errorType, Serializer.Deserialize<RpcResponse>(envelope).ErrorType);
            await WaitUntilAsync(() => _inbound.ActiveInboundCount == 0);
            Assert.Empty(Errors);
            Assert.Equal(0, CreditFrames);
            Assert.Equal(0, Streams.InboundReceiverCount);
        }

        public void AssertRejected(bool accepted, string expectedError)
        {
            Assert.False(accepted);
            Assert.Contains(expectedError, Assert.Single(Errors), StringComparison.Ordinal);
            Assert.Equal(MessageType.Error, _sent);
            Assert.Equal(0, Streams.InboundReceiverCount);
            Assert.Equal(0, CreditFrames);
            Assert.Equal(0, _inbound.ActiveInboundCount);
        }

        private Task SendAsync(ReadOnlyMemory<byte> frame, CancellationToken ct)
        {
            Assert.True(MessageFramer.TryReadFrameHeader(frame, out _, out var type));
            if (type == MessageType.StreamCredit)
            {
                CreditFrames++;
            }
            else
            {
                _sent = type;
                if (type == MessageType.Error)
                {
                    _error.TrySetResult(frame.ToArray());
                }
            }

            return Task.CompletedTask;
        }
    }

    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        while (!condition())
        {
            await Task.Delay(10, timeout.Token);
        }
    }

    private sealed class NonStreamingDispatcher : IServiceDispatcher, INonStreamingServiceDispatcher
    {
        public string ServiceName => "Plain";

        public Task DispatchAsync(
            string method,
            ReadOnlyMemory<byte> payload,
            ISerializer serializer,
            IInstanceRegistry registry,
            IBufferWriter<byte> output,
            CancellationToken ct = default) =>
            Task.CompletedTask;
    }
}
