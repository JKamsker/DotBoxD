using System.Reflection;
using DotBoxD.Capabilities;
using DotBoxD.Services.Peer;
using DotBoxD.Services.Transport;
using Xunit;

namespace DotBoxD.Services.Tests.Peer.Options;

/// <summary>
/// <see cref="RpcPeerOptions(RpcPeerOptions)"/> lets a host start from a ready-made profile (e.g. the plugin
/// boundary) and change single options in an initializer. A silently dropped option would weaken that profile, so
/// every public option is checked by reflection: the fixture must set each to a non-default value (a new option
/// fails here until it is covered) and the copy must carry it.
/// </summary>
public sealed class RpcPeerOptionsCopyTests
{
    [Fact]
    public void The_copy_constructor_carries_every_public_option()
    {
        var source = FullyCustomized();
        var defaults = new RpcPeerOptions();

        var copy = new RpcPeerOptions(source);

        foreach (var property in OptionProperties())
        {
            var expected = property.GetValue(source);
            Assert.False(Equals(expected, property.GetValue(defaults)), $"The fixture leaves {property.Name} at its default.");
            Assert.True(Equals(expected, property.GetValue(copy)), $"{property.Name} was not copied.");
        }
    }

    [Fact]
    public void An_initializer_on_the_copy_overrides_only_the_named_option()
    {
        var source = FullyCustomized();

        var copy = new RpcPeerOptions(source) { MaxInboundStreamBufferedBytes = 99 };

        Assert.Equal(99, copy.MaxInboundStreamBufferedBytes);
        Assert.Equal(7, source.MaxInboundStreamBufferedBytes);
        foreach (var property in OptionProperties().Where(p => p.Name != nameof(RpcPeerOptions.MaxInboundStreamBufferedBytes)))
        {
            Assert.True(Equals(property.GetValue(source), property.GetValue(copy)), $"{property.Name} changed.");
        }
    }

    [Fact]
    public void Copying_null_throws()
    {
        Assert.Throws<ArgumentNullException>(() => new RpcPeerOptions(null!));
    }

    [Fact]
    public void A_non_positive_stream_byte_bound_is_rejected()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new RpcPeerOptions { MaxInboundStreamBufferedBytes = 0 });
        Assert.Throws<ArgumentOutOfRangeException>(() => new RpcPeerOptions { MaxInboundStreamBufferedBytes = -1 });
        Assert.Null(new RpcPeerOptions().MaxInboundStreamBufferedBytes);
    }

    private static IEnumerable<PropertyInfo> OptionProperties() =>
        typeof(RpcPeerOptions)
            .GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Where(property => property.CanRead && property.SetMethod is { IsPublic: true });

    private static RpcPeerOptions FullyCustomized()
    {
        var identity = new PluginIdentity("copy", "1");
        return new RpcPeerOptions
        {
            RequestTimeout = TimeSpan.FromSeconds(3),
            ServiceProvider = new EmptyServiceProvider(),
            CapabilityAudit = NullCapabilityAuditSink.Instance,
            InboundCapabilitySession = new CapabilitySession(identity, 1),
            InboundCapabilityPolicy = new CapabilityPolicy(identity, 1, [], []),
            InboundCapabilityResolver = static (_, _, _) => null,
            InboundCapabilityAuthorizer = static (session, _, _, _) => CapabilityDecision.Denied(session, "test"),
            ExceptionTransformer = static _ => null,
            RejectInboundCalls = true,
            DisableInboundRequestCancellation = true,
            EnableLowAllocationValueTaskInvocations = true,
            InboundQueueCapacity = 7,
            MaxPendingRequests = 7,
            MaxConcurrentInboundDispatch = 7,
            MaxInboundStreamsPerRequest = 7,
            MaxInboundStreamsPerPeer = 7,
            MaxResponseStreamsPerPeer = 7,
            MaxAcceptedPeers = 7,
            MaxInboundBytes = 7,
            QueueFullMode = QueueFullMode.DropIncoming,
            InboundDrainTimeout = TimeSpan.FromSeconds(4),
            MaxInboundDecodedElements = 7,
            MaxProtocolErrorsPerSecond = 7,
            MaxInboundStreamBufferedBytes = 7,
            MaxPendingOutboundFrames = 7,
        };
    }

    private sealed class EmptyServiceProvider : IServiceProvider
    {
        public object? GetService(Type serviceType) => null;
    }
}
