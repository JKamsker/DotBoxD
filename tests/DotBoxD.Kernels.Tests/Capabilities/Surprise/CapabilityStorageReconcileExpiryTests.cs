using DotBoxD.Capabilities;
using DotBoxD.Hosting.Capabilities;
using Grant = DotBoxD.Capabilities.CapabilityGrant;
using Request = DotBoxD.Capabilities.CapabilityRequest;
using SharedPolicy = DotBoxD.Capabilities.CapabilityPolicy;
using static DotBoxD.Kernels.Tests.Capabilities.StorageLinkTestSupport;

namespace DotBoxD.Kernels.Tests.Capabilities;

public sealed class CapabilityStorageReconcileExpiryTests : IDisposable
{
    private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory("broker-reconcile-expiry-");
    private readonly CapabilityStorageRootRegistry _roots = new();

    [Fact]
    public async Task ReconcileDoesNotDeleteTemporaryFilesWhenWriteGrantExpired()
    {
        var context = Context(
            "reconcile.expired",
            _root.FullName,
            expiresAt: DateTimeOffset.UtcNow.AddMinutes(-1));
        var temporary = Path.Combine(_root.FullName, CapabilityStoragePathResolver.TemporaryPrefix + "expired");
        await File.WriteAllBytesAsync(temporary, new byte[4]);
        using var broker = new CapabilityStorageBroker(null, null, _roots);

        await Assert.ThrowsAsync<CapabilityStorageException>(() => broker.ReconcileAsync(context).AsTask());

        Assert.True(File.Exists(temporary));
    }

    [Fact]
    public async Task ReconcileSkipsWritableRootsThatNoLongerExist()
    {
        var missing = Path.Combine(_root.FullName, "missing");
        var context = Context("reconcile.missing", missing);
        using var broker = new CapabilityStorageBroker(null, null, _roots);

        var result = await broker.ReconcileAsync(context);

        Assert.Equal(new CapabilityStorageReconcileResult(0, 0, 0), result);
    }

    [Fact]
    public async Task ReconcileProcessesActiveRootsWhenAnotherRootHasExpired()
    {
        var active = _root.CreateSubdirectory("active");
        var expired = _root.CreateSubdirectory("expired");
        var activeTemporary = Path.Combine(active.FullName, CapabilityStoragePathResolver.TemporaryPrefix + "active");
        var expiredTemporary = Path.Combine(expired.FullName, CapabilityStoragePathResolver.TemporaryPrefix + "expired");
        await File.WriteAllBytesAsync(activeTemporary, new byte[1]);
        await File.WriteAllBytesAsync(expiredTemporary, new byte[1]);
        var identity = new PluginIdentity("reconcile.multiple", "1");
        Grant[] grants =
        [
            new("file.write", active.FullName + "/*", ["write"]),
            new("file.write", expired.FullName + "/*", ["write"], DateTimeOffset.UtcNow.AddMinutes(-1))
        ];
        var policy = new SharedPolicy(identity, 1, [new Request("file.write")], grants);
        var context = new CapabilityBrokerContext(new CapabilitySession(identity, 1), policy,
            new CapabilityResourceLimits(), null);
        using var broker = new CapabilityStorageBroker(null, null, _roots);

        var result = await broker.ReconcileAsync(context);

        Assert.Equal(1, result.RemovedTemporaryFiles);
        Assert.False(File.Exists(activeTemporary));
        Assert.True(File.Exists(expiredTemporary));
    }

    [Fact]
    public void ReconcileRequiresADirectoryGrantForTheCleanupRoot()
    {
        var identity = new PluginIdentity("reconcile.probe", "1");
        var grants = new Grant[]
        {
            new("file.write", Path.Combine(_root.FullName, ".dotboxd-reconcile"), ["write"])
        };
        var policy = new SharedPolicy(identity, 1, [new Request("file.write")], grants);
        var context = new CapabilityBrokerContext(new CapabilitySession(identity, 1), policy,
            new CapabilityResourceLimits(), null);

        Assert.Throws<CapabilityStorageException>(() => CapabilityStorageRoots.EnsureWritable(context, _root.FullName));
    }

    public void Dispose() => _root.Delete(recursive: true);
}
