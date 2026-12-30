using DotBoxD.Capabilities;
using DotBoxD.Plugins;

namespace DotBoxD.Kernels.Tests.Plugins.Inspection;

public sealed partial class ExplainInstallTests
{
    [Fact]
    public async Task ExplainInstallAsync_observes_pre_cancellation_before_invalid_package_diagnostics()
    {
        using var server = PluginServer.Create();
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();

        var exception = await Assert.ThrowsAsync<OperationCanceledException>(
            () => server.ExplainInstallAsync(Break(ProjectingPackage(), "subscription"), cancellationToken: cancellation.Token).AsTask());

        Assert.Equal(cancellation.Token, exception.CancellationToken);
    }

    [Fact]
    public async Task Session_ExplainInstallAsync_observes_pre_cancellation_before_invalid_package_diagnostics()
    {
        using var server = PluginServer.Create();
        using var session = server.CreateSession(new CapabilitySession(Identity, 1));
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();

        var exception = await Assert.ThrowsAsync<OperationCanceledException>(
            () => session.ExplainInstallAsync(Break(ProjectingPackage(), "subscription"), cancellationToken: cancellation.Token).AsTask());

        Assert.Equal(cancellation.Token, exception.CancellationToken);
    }
}
