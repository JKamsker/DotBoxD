namespace DotBoxD.Kernels.Game.Plugin.Tests;

// The generated facade exposes its control plane and connection, and its hold survives the connection's request
// timeout: it is re-issued until the host releases it.
public sealed partial class RemotePluginServerBuilderTests
{
    private static readonly TimeSpan HoldTimeout = TimeSpan.FromSeconds(5);

    [Fact]
    public async Task Hold_is_reissued_after_request_timeouts_until_the_host_releases_it()
    {
        var control = new RecordingGamePluginControlService { HoldTimeouts = 2 };
        using IGameWorldServer server = GamePluginServerBuilder.FromConnection(control, new FakeWorld()).Build();
        await server.StartAsync();

        var hold = server.HoldUntilShutdownAsync().AsTask();
        while (control.Calls.Count(call => call == "hold") < 3)
        {
            Assert.False(hold.IsCompleted);
            await Task.Delay(10);
        }

        Assert.False(hold.IsCompleted);
        control.SignalShutdown();
        await hold.WaitAsync(HoldTimeout);
    }

    [Fact]
    public async Task Control_plane_is_the_supplied_proxy_and_a_caller_owned_connection_is_not_exposed()
    {
        var control = new RecordingGamePluginControlService();
        using IGameWorldServer server = GamePluginServerBuilder.FromConnection(control, new FakeWorld()).Build();
        await server.StartAsync();

        Assert.Same(control, server.ControlPlane);
        Assert.Null(server.Connection);
    }
}
