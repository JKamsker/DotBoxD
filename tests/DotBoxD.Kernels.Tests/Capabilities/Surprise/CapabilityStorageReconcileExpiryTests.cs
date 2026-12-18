using DotBoxD.Hosting.Capabilities;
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

    public void Dispose() => _root.Delete(recursive: true);
}
