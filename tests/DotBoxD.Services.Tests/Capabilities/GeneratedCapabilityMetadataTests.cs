using DotBoxD.Services.Server;
using DotBoxD.Services.Tests.GeneratedFixtures;
using Xunit;

namespace DotBoxD.Services.Tests.Capabilities;

public sealed class GeneratedCapabilityMetadataTests
{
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
