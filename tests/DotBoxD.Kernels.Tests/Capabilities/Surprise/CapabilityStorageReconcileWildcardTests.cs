using DotBoxD.Capabilities;
using DotBoxD.Hosting.Capabilities;
using SharedCapabilityGrant = DotBoxD.Capabilities.CapabilityGrant;
using SharedCapabilityRequest = DotBoxD.Capabilities.CapabilityRequest;

namespace DotBoxD.Kernels.Tests.Capabilities;

public sealed class CapabilityStorageReconcileWildcardTests : IDisposable
{
    private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory("broker-reconcile-wildcard-");

    [Fact]
    public async Task ReconcileIncludesWildcardFileGrantRoots()
    {
        var identity = new PluginIdentity("reconcile-wildcard", "1");
        var policy = new CapabilityPolicy(
            identity,
            1,
            [new SharedCapabilityRequest("file.write")],
            [new SharedCapabilityGrant("file.*", _root.FullName + "/*", ["write"])]);
        var context = new CapabilityBrokerContext(
            new CapabilitySession(identity, 1),
            policy,
            new CapabilityResourceLimits());
        var temporary = Path.Combine(_root.FullName, CapabilityStoragePathResolver.TemporaryPrefix + "crash");
        await File.WriteAllBytesAsync(temporary, [1, 2, 3]);

        using var broker = new CapabilityStorageBroker(null, null, new CapabilityStorageRootRegistry());
        var result = await broker.ReconcileAsync(context);

        Assert.Equal(new CapabilityStorageReconcileResult(1, 0, 0), result);
        Assert.False(File.Exists(temporary));
    }

    public void Dispose() => _root.Delete(recursive: true);
}
