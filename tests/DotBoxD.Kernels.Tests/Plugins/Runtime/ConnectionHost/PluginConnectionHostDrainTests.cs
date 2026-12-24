using DotBoxD.Plugins;
using DotBoxD.Pushdown.Services;
using DotBoxD.Services.Peer;
using DotBoxD.Services.Testing;
using DotBoxD.Services.Transport;

namespace DotBoxD.Kernels.Tests.Plugins;

// Regression: the plugin's session (and so its kernels) is disposed on the peer's Disconnected event, which
// used to wait for every in-flight host handler. A host handler that ignores cancellation kept a gone
// plugin's kernels alive indefinitely. The default plugin profile now bounds that drain.
public sealed class PluginConnectionHostDrainTests
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(20);

    [Fact]
    public async Task Default_profile_disposes_the_session_when_a_host_handler_ignores_cancellation()
    {
        var (serverChannel, clientChannel) = InMemoryRpcChannel.CreatePair();
        using var server = PluginServer.Create();
        var probe = new StuckProbe();
        PluginSession? session = null;

        await using var host = await PluginConnectionHost<object>.StartAsync(
            server,
            new SingleConnectionServerTransport(serverChannel, ownsConnection: true),
            (peer, connectionSession) =>
            {
                session = connectionSession;
                peer.Provide<IPluginBoundaryFloodProbe>(probe);
                return new object();
            });

        var plugin = await RpcMessagePackIpc.ConnectAsync(
            new SingleConnectionTransport(clientChannel, ownsConnection: true),
            new RpcPeerOptions { RequestTimeout = Timeout });
        var call = plugin.Get<IPluginBoundaryFloodProbe>().WaitAsync(1).AsTask();
        await probe.Entered.WaitAsync(Timeout);

        try
        {
            await plugin.DisposeAsync();
            await host.Disconnected.WaitAsync(Timeout);

            Assert.False(probe.Completed);
            Assert.Throws<ObjectDisposedException>(() => session!.Uninstall("any"));
        }
        finally
        {
            probe.Release();
            _ = await Record.ExceptionAsync(() => call);
        }
    }

    private sealed class StuckProbe : IPluginBoundaryFloodProbe
    {
        private readonly TaskCompletionSource _entered = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource _release = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private volatile bool _completed;

        public Task Entered => _entered.Task;

        public bool Completed => _completed;

        public async ValueTask<int> WaitAsync(int value, CancellationToken cancellationToken = default)
        {
            _entered.TrySetResult();
            await _release.Task.ConfigureAwait(false);
            _completed = true;
            return value;
        }

        public void Release() => _release.TrySetResult();
    }
}
