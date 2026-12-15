using System.Runtime.CompilerServices;
using DotBoxD.Capabilities;
using DotBoxD.Codecs.MessagePack;
using DotBoxD.Services.Diagnostics;
using DotBoxD.Services.Exceptions;
using DotBoxD.Services.Peer;
using DotBoxD.Services.Server;
using DotBoxD.Services.Tests.GeneratedFixtures;
using DotBoxD.Services.Tests.Support;
using Xunit;

namespace DotBoxD.Services.Tests.Capabilities;

public sealed class GeneratedCapabilityMetadataTests
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(5);

    [Fact]
    public void Generated_dispatcher_exposes_capability_metadata()
    {
        var method = Assert.Single(
            GeneratedServiceRegistry.GetService<IDispatchCancellationService>().Methods,
            candidate => candidate.Name == nameof(IDispatchCancellationService.Record));
        Assert.Equal("rpc.dispatch", method.CapabilityId);

        var dispatcher = GeneratedServiceRegistry.CreateDispatcher<IDispatchCancellationService>(
            new RecordingService());
        var metadata = Assert.IsAssignableFrom<ICapabilityMetadataDispatcher>(dispatcher);
        Assert.True(metadata.TryGetCapabilityId(method.WireName, out var capabilityId));
        Assert.Equal("rpc.dispatch", capabilityId);
    }

    [Theory]
    [InlineData(nameof(ICapabilityMetadataService.ValueAsync), "cap.valuetask")]
    [InlineData(nameof(ICapabilityMetadataService.FireAsync), "cap.noresponse")]
    [InlineData(nameof(ICapabilityMetadataService.StreamAsync), "cap.stream")]
    [InlineData(nameof(ICapabilityMetadataService.OpenAsync), "cap.nested")]
    [InlineData(nameof(ICapabilityMetadataBase.BaseAsync), "cap.base")]
    [InlineData(nameof(ICapabilityMetadataService.UngatedAsync), null)]
    public void Every_method_shape_reports_the_same_capability_in_metadata_and_dispatcher(string name, string? expected)
    {
        var method = Assert.Single(
            GeneratedServiceRegistry.GetService<ICapabilityMetadataService>().Methods,
            candidate => candidate.Name == name);
        var dispatcher = Assert.IsAssignableFrom<ICapabilityMetadataDispatcher>(
            GeneratedServiceRegistry.CreateDispatcher<ICapabilityMetadataService>(new MetadataService()));

        Assert.Equal(expected, method.CapabilityId);
        Assert.Equal(expected is not null, dispatcher.TryGetCapabilityId(method.WireName, out var capabilityId));
        Assert.Equal(expected, capabilityId);
    }

    [Fact]
    public void Nested_sub_service_dispatcher_reports_its_own_capability()
    {
        var method = Assert.Single(GeneratedServiceRegistry.GetService<ICapabilityMetadataChild>().Methods);
        var dispatcher = Assert.IsAssignableFrom<ICapabilityMetadataDispatcher>(
            GeneratedServiceRegistry.CreateDispatcher<ICapabilityMetadataChild>(new ChildService()));

        Assert.Equal("cap.child", method.CapabilityId);
        Assert.True(dispatcher.TryGetCapabilityId(method.WireName, out var capabilityId));
        Assert.Equal("cap.child", capabilityId);
    }

    [Fact]
    public async Task Generated_metadata_gates_every_call_shape_under_a_shared_policy()
    {
        const string service = nameof(ICapabilityMetadataService);
        const string child = service + "/" + nameof(ICapabilityMetadataChild);
        var identity = new PluginIdentity("metadata", "1");
        string[] ids = ["cap.base", "cap.valuetask", "cap.noresponse", "cap.stream", "cap.nested", "cap.child"];
        CapabilityGrant[] grants =
        [
            new("cap.base", service, ["BaseAsync"]),
            new("cap.valuetask", service, ["ValueAsync"]),
            new("cap.noresponse", service, ["FireAsync"]),
            new("cap.stream", service, ["stream"]),
            new("cap.nested", service, ["OpenAsync"]),
            new("cap.child", child, ["ReadAsync"])
        ];
        var policy = new CapabilityPolicy(identity, 1, ids.Select(id => new CapabilityRequest(id)), grants);
        var serializer = new MessagePackRpcSerializer();
        var (left, right) = InMemoryPipe.CreateConnectionPair();
        await using var server = RpcPeer.Over(left, serializer, new RpcPeerOptions
        {
            InboundCapabilitySession = new CapabilitySession(identity, 1),
            InboundCapabilityPolicy = policy
        }).ProvideCapabilityMetadataService(new MetadataService()).Start();
        await using var client = RpcPeer.Over(right, serializer, new RpcPeerOptions { RequestTimeout = Timeout }).Start();
        var proxy = client.Get<ICapabilityMetadataService>();

        Assert.Equal(1, await proxy.BaseAsync(1));
        Assert.Equal(2, await proxy.ValueAsync(2));
        await proxy.FireAsync();
        var streamed = new List<int>();
        await foreach (var item in proxy.StreamAsync())
        {
            streamed.Add(item);
        }

        Assert.Equal([1, 2], streamed);
        Assert.Equal(7, await (await proxy.OpenAsync()).ReadAsync());
        var denied = await Assert.ThrowsAsync<RemoteServiceException>(() => proxy.UngatedAsync());
        Assert.Equal(RpcErrorTypes.CapabilityDenied, denied.RemoteExceptionType);
    }

    private sealed class MetadataService : ICapabilityMetadataService
    {
        public Task<int> BaseAsync(int value, CancellationToken ct = default) => Task.FromResult(value);

        public ValueTask<int> ValueAsync(int value, CancellationToken ct = default) => new(value);

        public ValueTask FireAsync(CancellationToken ct = default) => default;

        public async IAsyncEnumerable<int> StreamAsync([EnumeratorCancellation] CancellationToken ct = default)
        {
            await Task.Yield();
            yield return 1;
            yield return 2;
        }

        public Task<ICapabilityMetadataChild> OpenAsync(CancellationToken ct = default)
            => Task.FromResult<ICapabilityMetadataChild>(new ChildService());

        public Task<int> UngatedAsync(CancellationToken ct = default) => Task.FromResult(0);
    }

    private sealed class ChildService : ICapabilityMetadataChild
    {
        public Task<int> ReadAsync(CancellationToken ct = default) => Task.FromResult(7);
    }

    private sealed class RecordingService : IDispatchCancellationService
    {
        public int Record(int value) => value;

        public Task<int> RecordAfterCancelAsync(int value, CancellationToken ct = default) =>
            Task.FromResult(value);

        public void CancelVoid(CancellationToken ct = default)
        {
        }

        public Task CancelTaskAsync(CancellationToken ct = default) => Task.CompletedTask;

        public ValueTask CancelValueTaskAsync(CancellationToken ct = default) => ValueTask.CompletedTask;
    }
}
