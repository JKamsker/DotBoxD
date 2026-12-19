using System.Diagnostics;
using System.Net;
using System.Text;
using DotArena.Server.Operator;
using DotArena.Server.Plugins.Lifecycle;
using Microsoft.AspNetCore.Http;

namespace DotArena.Tests.Server.Security;

// A worker's stderr and the operator API's transport: neither may let a plugin or a network observer cost the host.
public sealed class WorkerOutputTests
{
    [Fact]
    public async Task Stderr_within_budget_is_forwarded_line_by_line()
    {
        var lines = new List<string>();
        var flooded = false;

        await PluginLauncher.PumpAsync(Reader("one\r\ntwo\n\nthree"), lines.Add, new OutputPacer(1024, TimeSpan.FromSeconds(1), 3), () => flooded = true);

        Assert.Equal(["one", "two", "three"], lines);
        Assert.False(flooded);
    }

    [Fact]
    public async Task A_sustained_stderr_flood_is_paced_and_then_reported()
    {
        var flooded = false;
        var clock = Stopwatch.StartNew();

        // 1 MB against a budget of 4 K characters per 50 ms: the pump waits out each window, then gives up.
        await PluginLauncher.PumpAsync(Reader(new string('x', 1024 * 1024)), _ => { }, new OutputPacer(4096, TimeSpan.FromMilliseconds(50), 3), () => flooded = true);

        Assert.True(flooded);
        Assert.True(clock.Elapsed >= TimeSpan.FromMilliseconds(100), "the pump did not wait out over-budget windows");
    }

    [Fact]
    public async Task A_burst_followed_by_quiet_is_not_a_flood()
    {
        var pacer = new OutputPacer(100, TimeSpan.FromMilliseconds(30), 2);

        Assert.True(await pacer.TakeAsync(500));
        await Task.Delay(TimeSpan.FromMilliseconds(100));
        Assert.True(await pacer.TakeAsync(500));
    }

    [Theory]
    [InlineData("127.0.0.1", false, true)]
    [InlineData("::1", false, true)]
    [InlineData("::ffff:127.0.0.1", false, true)]
    [InlineData("203.0.113.7", false, false)]
    [InlineData("203.0.113.7", true, true)]
    public void The_operator_api_needs_https_off_this_machine(string remote, bool https, bool allowed)
    {
        var context = new DefaultHttpContext();
        context.Connection.RemoteIpAddress = IPAddress.Parse(remote);
        context.Request.IsHttps = https;

        Assert.Equal(allowed, OperatorApi.Confidential(context));
    }

    private static StreamReader Reader(string text) => new(new MemoryStream(Encoding.UTF8.GetBytes(text)));
}
