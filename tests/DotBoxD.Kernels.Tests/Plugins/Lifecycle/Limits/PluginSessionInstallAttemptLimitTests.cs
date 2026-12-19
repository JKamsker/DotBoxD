using DotBoxD.Plugins;
using static DotBoxD.Kernels.Tests.Plugins.Lifecycle.Limits.SessionLimitTestPackages;

namespace DotBoxD.Kernels.Tests.Plugins.Lifecycle.Limits;

// PluginSessionOptions.MaxInstallAttempts bounds how many installs one session may start over its lifetime, so a
// plugin cannot make the host compile forever by retrying failing packages or hot-replacing one id.
public sealed class PluginSessionInstallAttemptLimitTests
{
    [Fact]
    public async Task Failed_and_replacement_installs_count_against_the_budget()
    {
        using var server = CreateServer();
        using var session = server.CreateSession(new PluginSessionOptions { MaxInstallAttempts = 3 });

        await session.InstallAsync(Event("a"));
        Assert.Equal("DBXK011", await RefusalCode(() => session.InstallAsync(Malformed())));
        await session.InstallAndWireAsync(Event("a"), static _ => { });

        Assert.Equal("DBXK069", await RefusalCode(() => session.InstallAsync(Event("a"))));
        Assert.Equal("DBXK069", await RefusalCode(() => session.InstallStagedAsync(Malformed())));
        Assert.True(session.Owns("a"));
    }

    [Fact]
    public async Task Cancelled_installs_count_and_uninstall_does_not_refund()
    {
        using var server = CreateServer();
        using var session = server.CreateSession(new PluginSessionOptions { MaxInstallAttempts = 2 });
        using var cancellation = new CancellationTokenSource();

        // Cancelled after the kernel was compiled and staged, so the install is rolled back.
        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await session.InstallAndWireAsync(
            Event("a"),
            _ => cancellation.Cancel(),
            cancellationToken: cancellation.Token));
        Assert.False(session.Owns("a"));
        await session.InstallAsync(Event("a"));
        Assert.True(session.Uninstall("a"));

        Assert.Equal("DBXK069", await RefusalCode(() => session.InstallAsync(Event("a"))));
    }

    [Fact]
    public async Task Attempts_refused_by_the_kernel_cap_still_count()
    {
        using var server = CreateServer();
        using var session = server.CreateSession(new PluginSessionOptions { MaxOwnedKernels = 1, MaxInstallAttempts = 3 });

        await session.InstallAsync(Event("a"));
        Assert.Equal("DBXK068", await RefusalCode(() => session.InstallAsync(Event("b"))));
        Assert.Equal("DBXK068", await RefusalCode(() => session.InstallAsync(Event("b"))));

        Assert.Equal("DBXK069", await RefusalCode(() => session.InstallAsync(Event("a"))));
    }

    [Fact]
    public async Task Server_default_budget_is_per_session()
    {
        using var server = CreateServer(new PluginSessionOptions { MaxInstallAttempts = 1 });
        using var first = server.CreateSession();
        using var second = server.CreateSession();

        await first.InstallAsync(Event("a"));
        Assert.Equal("DBXK069", await RefusalCode(() => first.InstallAsync(Event("a"))));

        await second.InstallAsync(Event("b"));
        Assert.True(second.Owns("b"));
    }
}
